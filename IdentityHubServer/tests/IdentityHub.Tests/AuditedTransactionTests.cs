using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public sealed class AuditedTransactionTests : IDisposable
{
    private readonly AuditTestHost host = new(new() { ["Audit:ChainLockTimeoutSeconds"] = "1" });

    public void Dispose() => host.Dispose();

    private void AssertUnavailable(Result result, string eventName)
    {
        Assert.Equal(ErrorKind.Unavailable, result.Kind);
        Assert.Equal(ErrorCodes.AuditUnavailable, result.Code);
        Assert.Equal((1, eventName), (host.Health.GetStatus().WriteFailures, host.Health.GetStatus().LastWriteFailureEvent));
        Assert.Contains(host.Logs.Logs, log => log.Message.StartsWith($"AUDIT_WRITE_FAILED event={eventName}"));
        host.Telemetry.Single(MetricNames.AuditWriteFailures);
        host.Telemetry.Single(MetricNames.AuditWriteDuration);
    }

    [Fact]
    public async Task Success_WritesTheOperationAndTheEvent()
    {
        Assert.True((await host.CreateRoleAsync("Support")).IsSuccess);

        Assert.True(await host.RoleExistsAsync("Support"));
        var log = Assert.Single(await host.LogsAsync());
        Assert.Equal((AuditAction.RoleCreated, "Support", 1L), (log.Action, log.Details, log.Sequence));
        Assert.True((await host.VerifyAsync()).Verified);
        Assert.True(host.Telemetry.Single(MetricNames.AuditWriteDuration).Value >= 0);
        Assert.Empty(host.Telemetry.Of(MetricNames.AuditWriteFailures));
        Assert.Empty(host.Telemetry.Of(MetricNames.AuditIntegrityBroken));
    }

    [Fact]
    public async Task AuditFailure_UndoesTheOperation()
    {
        await host.SqlAsync(AuditTestHost.BlockInserts);

        AssertUnavailable(await host.CreateRoleAsync("Support"), nameof(AuditAction.RoleCreated));

        Assert.False(await host.RoleExistsAsync("Support"));
        Assert.Empty(await host.LogsAsync());
    }

    [Fact]
    public async Task DuplicatedSequence_UndoesTheOperation()
    {
        await host.SqlAsync(
            """
            CREATE TRIGGER TR_Test_Duplicate BEFORE INSERT ON AuditLogs WHEN NEW.Action = 'RoleCreated' BEGIN
                INSERT INTO AuditLogs (Id, OccurredAt, Action, Succeeded, HashVersion, Sequence)
                VALUES ('X', '2026-12-01 00:00:00', 'Logout', 1, 0, NEW.Sequence);
            END;
            """);

        AssertUnavailable(await host.CreateRoleAsync("Support"), nameof(AuditAction.RoleCreated));

        Assert.False(await host.RoleExistsAsync("Support"));
        Assert.Empty(await host.LogsAsync());
    }

    [Fact]
    public async Task EntryFailure_UndoesTheOperation()
    {
        var result = await host.ScopedAsync(services =>
            services.GetRequiredService<IAuditedTransaction>().ExecuteAsync<string>(
                async _ =>
                {
                    await services.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(new ApplicationRole("Support"));
                    return Result<string>.Success("id");
                },
                _ => throw new InvalidOperationException("boom"),
                CancellationToken.None));

        AssertUnavailable(result, AuditFailureReporter.UnknownEvent);
        Assert.False(await host.RoleExistsAsync("Support"));
    }

    [Fact]
    public async Task LockTimeout_DoesNotRunTheOperation()
    {
        using (await host.Services.GetRequiredService<AuditChainLock>().AcquireAsync(CancellationToken.None))
        {
            AssertUnavailable(await host.CreateRoleAsync("Support"), AuditFailureReporter.UnknownEvent);
        }

        Assert.False(await host.RoleExistsAsync("Support"));
        Assert.True((await host.CreateRoleAsync("Support")).IsSuccess);
    }

    [Fact]
    public async Task OperationFailure_ReturnsTheSameResultWithoutTheCriticalEvent()
    {
        await host.CreateRoleAsync("Support");

        var result = await host.CreateRoleAsync("Support");

        Assert.Equal(ErrorCodes.RoleNameInUse, result.Code);
        Assert.Single(await host.LogsAsync());
        Assert.Equal(0, host.Health.GetStatus().WriteFailures);
    }

    [Fact]
    public async Task OperationFailure_UndoesWhatWasAlreadySaved()
    {
        await host.ScopedAsync(async services =>
        {
            var context = services.GetRequiredService<AppDbContext>();
            await services.GetRequiredService<IAuditedTransaction>().ExecuteAsync(
                async token =>
                {
                    context.Roles.Add(new ApplicationRole("Support"));
                    await context.SaveChangesAsync(token);
                    return Result.Failure(ErrorKind.Conflict, "Refused.", ErrorCodes.RoleInUse);
                },
                () => AuditTestHost.Entry(),
                CancellationToken.None);
            Assert.Empty(context.ChangeTracker.Entries());
            return true;
        });

        Assert.False(await host.RoleExistsAsync("Support"));
    }

    [Fact]
    public async Task OperationException_RollsBackAndPropagates()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.ScopedAsync(services =>
            services.GetRequiredService<IAuditedTransaction>().ExecuteAsync(
                async _ =>
                {
                    await services.GetRequiredService<RoleManager<ApplicationRole>>().CreateAsync(new ApplicationRole("Support"));
                    throw new InvalidOperationException("boom");
                },
                () => AuditTestHost.Entry(),
                CancellationToken.None)));

        Assert.False(await host.RoleExistsAsync("Support"));
        Assert.Empty(await host.LogsAsync());
        Assert.Equal(0, host.Health.GetStatus().WriteFailures);
        Assert.True((await host.CreateRoleAsync("Support")).IsSuccess);
    }

    [Fact]
    public async Task ParallelOperations_KeepTheChainWithoutGapsOrDuplicates()
    {
        const int count = 30;
        using var parallel = new AuditTestHost(new() { ["Audit:ChainLockTimeoutSeconds"] = "60" });

        var results = await Task.WhenAll(Enumerable.Range(0, count).Select(async index =>
        {
            await Task.Yield();
            await parallel.RecordAsync(1);
            return await parallel.CreateRoleAsync($"Role {index}");
        }));

        Assert.All(results, result => Assert.True(result.IsSuccess, result.Error));
        Assert.Equal(
            Enumerable.Range(1, count * 2).Select(value => (long?)value),
            (await parallel.LogsAsync()).Select(log => log.Sequence));

        var verification = await parallel.VerifyAsync();
        Assert.True(verification.Verified, verification.Reason);
        Assert.Equal(count * 2, verification.Checked);
    }
}
