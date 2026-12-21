using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public sealed class AuditServiceTests : IDisposable
{
    private readonly AuditTestHost host = new();

    public void Dispose() => host.Dispose();

    [Fact]
    public async Task Record_ResolvesActorEmailAndTruncatesDetails()
    {
        await host.QueryAsync(context =>
        {
            context.Users.Add(new ApplicationUser { Id = "user-1", UserName = "a@identityhub.dev", Email = "a@identityhub.dev", FullName = "A" });
            return context.SaveChangesAsync();
        });

        await host.ScopedAsync(async services =>
        {
            await services.GetRequiredService<IAuditService>().RecordAsync(
                AuditTestHost.Entry(AuditAction.LoginSuccess, new string('x', 1500)) with { ActorUserId = "user-1", ActorEmail = null },
                CancellationToken.None);
            return true;
        });

        var log = Assert.Single(await host.LogsAsync());
        Assert.Equal("a@identityhub.dev", log.ActorEmail);
        Assert.Equal(AuditMetadataSanitizer.ValueMaxLength, log.Details!.Length);
    }

    [Fact]
    public async Task Record_TakesPartInTheChain()
    {
        await host.RecordAsync(3);

        var logs = await host.LogsAsync();
        Assert.Equal([1, 2, 3], logs.Select(log => log.Sequence!.Value));
        Assert.Equal([AuditHasher.Genesis, logs[0].Hash, logs[1].Hash], logs.Select(log => log.PreviousHash));
        Assert.All(logs, log => Assert.Equal(("k1", 1, 64), (log.HashKeyId, log.HashVersion, log.Hash!.Length)));
    }

    [Fact]
    public async Task Record_WhenStorageFails_DoesNotThrowCountsTheFailureAndLeavesNothingPending()
    {
        await host.SqlAsync(AuditTestHost.BlockInserts);

        await host.ScopedAsync(async services =>
        {
            await services.GetRequiredService<IAuditService>().RecordAsync(
                AuditTestHost.Entry(AuditAction.LoginFailed, "sensitive detail"), CancellationToken.None);
            Assert.Empty(services.GetRequiredService<AppDbContext>().ChangeTracker.Entries());
            return true;
        });

        var status = host.Health.GetStatus();
        Assert.Equal(1, status.WriteFailures);
        host.Telemetry.Single(MetricNames.AuditWriteFailures);
        Assert.Equal(nameof(AuditAction.LoginFailed), status.LastWriteFailureEvent);
        Assert.NotNull(status.LastWriteFailureAtUtc);

        var log = Assert.Single(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_WRITE_FAILED"));
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Equal("AUDIT_WRITE_FAILED event=LoginFailed exception=DbUpdateException", log.Message);
        Assert.Null(log.Exception);
        Assert.DoesNotContain(host.Logs.Logs, item => item.Message.Contains("sensitive detail"));
    }
}
