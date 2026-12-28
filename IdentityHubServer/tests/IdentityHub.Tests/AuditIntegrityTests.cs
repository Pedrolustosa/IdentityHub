using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public sealed class AuditIntegrityTests : IDisposable
{
    private readonly AuditTestHost host = new(new() { [AuditTestHost.SealExistingOnStartup] = "true" });

    public void Dispose() => host.Dispose();

    private static AuditLog Unsealed(int minute, string details) => new()
    {
        Id = Guid.NewGuid(),
        OccurredAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(minute),
        Action = AuditAction.LoginSuccess,
        Details = details,
        Succeeded = true
    };

    private Task InsertAsync(params IEnumerable<AuditLog> logs) => host.QueryAsync(context =>
    {
        context.AuditLogs.AddRange(logs);
        return context.SaveChangesAsync();
    });

    private async Task AssertBrokenAsync(long sequence, string reason)
    {
        var verification = await host.VerifyAsync();

        Assert.False(verification.Verified);
        Assert.Equal((sequence, reason), (verification.FirstBrokenSequence, verification.Reason));

        var integrity = host.Health.GetStatus().Integrity;
        Assert.Equal((false, sequence, reason), (integrity.Verified, integrity.FirstBrokenSequence, integrity.Reason));
        host.Telemetry.Single(MetricNames.AuditIntegrityBroken);

        var log = Assert.Single(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_INTEGRITY_BROKEN"));
        Assert.Equal(LogLevel.Error, log.Level);
        Assert.Equal($"AUDIT_INTEGRITY_BROKEN sequence={sequence} reason={reason}", log.Message);
    }

    [Fact]
    public async Task Chain_TwoRecordsInTheSameTransaction_AreLinkedBeforeSaving()
    {
        await host.ScopedAsync(async services =>
        {
            var writer = services.GetRequiredService<AuditLogWriter>();
            var first = await writer.AppendAsync(AuditTestHost.Entry(), CancellationToken.None);
            var second = await writer.AppendAsync(AuditTestHost.Entry(), CancellationToken.None);

            Assert.Equal((1L, AuditHasher.Genesis), (first.Sequence, first.PreviousHash));
            Assert.Equal((2L, first.Hash), (second.Sequence, second.PreviousHash));

            return await services.GetRequiredService<AppDbContext>().SaveChangesAsync();
        });

        Assert.Equal(2, (await host.VerifyAsync()).Checked);
    }

    [Fact]
    public async Task Verify_ChainLongerThanOneBatch_IsCheckedToTheEnd()
    {
        const int count = AuditIntegrityVerifier.BatchSize + 5;
        await InsertAsync(Enumerable.Range(0, count).Select(index => Unsealed(index, $"event {index}")));
        await host.BackfillAsync();

        var verification = await host.VerifyAsync();

        Assert.True(verification.Verified, verification.Reason);
        Assert.Equal(count, verification.Checked);
        Assert.True(host.Health.GetStatus().Integrity.Verified);
        Assert.NotNull(host.Health.GetStatus().Integrity.LastVerifiedAtUtc);

        await host.TamperAsync($"UPDATE AuditLogs SET Details = 'x' WHERE Sequence = {count - 2}");
        await AssertBrokenAsync(count - 2, AuditIntegrityReasons.HashMismatch);
    }

    [Theory]
    [InlineData("UPDATE AuditLogs SET Details = 'Admin' WHERE Sequence = 3", 3, AuditIntegrityReasons.HashMismatch)]
    [InlineData("UPDATE AuditLogs SET Action = 'NotAnAction' WHERE Sequence = 3", 3, AuditIntegrityReasons.HashMismatch)]
    [InlineData("UPDATE AuditLogs SET HashVersion = 2 WHERE Sequence = 3", 3, AuditIntegrityReasons.HashMismatch)]
    [InlineData("DELETE FROM AuditLogs WHERE Sequence = 3", 3, AuditIntegrityReasons.SequenceGap)]
    [InlineData("DELETE FROM AuditLogs WHERE Sequence = 1", 1, AuditIntegrityReasons.SequenceGap)]
    [InlineData("UPDATE AuditLogs SET PreviousHash = 'x' WHERE Sequence = 3", 3, AuditIntegrityReasons.PreviousHashMismatch)]
    [InlineData("UPDATE AuditLogs SET HashKeyId = 'k2' WHERE Sequence = 3", 3, AuditIntegrityReasons.UnknownKey)]
    [InlineData(
        "UPDATE AuditLogs SET Sequence = 99 WHERE Sequence = 3; UPDATE AuditLogs SET Sequence = 3 WHERE Sequence = 4; UPDATE AuditLogs SET Sequence = 4 WHERE Sequence = 99",
        3, AuditIntegrityReasons.PreviousHashMismatch)]
    [InlineData(
        "INSERT INTO AuditLogs (Id, OccurredAt, Action, Succeeded, HashVersion) VALUES ('11111111-2222-3333-4444-555555555555', '2026-12-01 00:00:00', 'Logout', 1, 0)",
        6, AuditIntegrityReasons.SequenceGap)]
    public async Task Verify_TamperedChain_PointsToTheFirstBrokenRecord(string sql, long sequence, string reason)
    {
        await host.RecordAsync(5);
        await host.TamperAsync(sql);

        await AssertBrokenAsync(sequence, reason);
    }

    [Fact]
    public async Task Verify_AfterRotatingTheKey_NeedsThePreviousKeyInTheList()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"identityhub-rotation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var connection = $"Data Source={Path.Combine(folder, "test.db")}";
        var (oldKey, newKey) = (TestSecrets.NewJwtKey(), TestSecrets.NewJwtKey());

        AuditTestHost Start(string keyId, string key, bool keepsOldKey = false)
        {
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connection,
                ["Audit:IntegrityKeyId"] = keyId,
                ["Audit:IntegrityKey"] = key
            };

            if (keepsOldKey)
            {
                settings["Audit:PreviousIntegrityKeys:0:KeyId"] = "k1";
                settings["Audit:PreviousIntegrityKeys:0:Key"] = oldKey;
            }

            return new AuditTestHost(settings);
        }

        try
        {
            using (var before = Start("k1", oldKey))
            {
                await before.RecordAsync(2);
            }

            using (var during = Start("k2", newKey, keepsOldKey: true))
            {
                await during.RecordAsync(2);
                var verification = await during.VerifyAsync();

                Assert.True(verification.Verified, verification.Reason);
                Assert.Equal(4, verification.Checked);
                Assert.Equal(["k1", "k1", "k2", "k2"], (await during.LogsAsync()).Select(log => log.HashKeyId));
            }

            using (var without = Start("k2", newKey))
            {
                var verification = await without.VerifyAsync();

                Assert.Equal(
                    (1L, AuditIntegrityReasons.UnknownKey), (verification.FirstBrokenSequence, verification.Reason));
                Assert.DoesNotContain(
                    without.Logs.Logs, log => log.Message.Contains(oldKey) || log.Message.Contains(newKey));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task SaveChanges_ChangingOrRemovingASealedRecord_Fails()
    {
        await host.RecordAsync(1);

        foreach (var change in new Action<AppDbContext, AuditLog>[]
                 {
                     (_, log) => log.Details = "changed",
                     (_, log) => log.Hash = null,
                     (context, log) => context.Remove(log)
                 })
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.QueryAsync(async context =>
            {
                change(context, await context.AuditLogs.SingleAsync());
                return await context.SaveChangesAsync();
            }));

            Assert.Equal(AuditImmutabilityInterceptor.ErrorMessage, exception.Message);
        }

        Assert.True((await host.VerifyAsync()).Verified);
    }

    [Theory]
    [InlineData("UPDATE AuditLogs SET Details = 'x'")]
    [InlineData("UPDATE AuditLogs SET Hash = NULL")]
    [InlineData("DELETE FROM AuditLogs")]
    public async Task DirectSql_OnASealedRecord_IsBlockedByTheTriggers(string sql)
    {
        await host.RecordAsync(1);

        var exception = await Assert.ThrowsAsync<SqliteException>(() => host.SqlAsync(sql));

        Assert.Contains("audit_log_is_immutable", exception.Message);
        Assert.Equal("event 0", Assert.Single(await host.LogsAsync()).Details);
    }

    [Fact]
    public async Task Triggers_OnAnUnsealedRecord_AllowSealingButNotDeleting()
    {
        await InsertAsync(Unsealed(0, "old"));

        await Assert.ThrowsAsync<SqliteException>(() => host.SqlAsync("DELETE FROM AuditLogs"));

        Assert.Equal(1, await host.BackfillAsync());
        await Assert.ThrowsAsync<SqliteException>(() => host.SqlAsync("UPDATE AuditLogs SET Details = 'x'"));
    }

    [Fact]
    public async Task Backfill_SealsInDateOrderAndTheSecondRunChangesNothing()
    {
        const int count = AuditChainBackfill.BatchSize + 2;
        await InsertAsync(Enumerable.Range(0, count).Reverse().Select(index => Unsealed(index, $"event {index}")));

        Assert.Equal(count, await host.BackfillAsync());

        var sealedLogs = await host.LogsAsync();
        Assert.Equal(Enumerable.Range(0, count).Select(index => $"event {index}"), sealedLogs.Select(log => log.Details));
        var warning = Assert.Single(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_CHAIN"));
        Assert.Equal((LogLevel.Warning, $"AUDIT_CHAIN_BACKFILLED count={count}"), (warning.Level, warning.Message));

        Assert.Equal(0, await host.BackfillAsync());
        Assert.Equal(sealedLogs.Select(log => log.Hash), (await host.LogsAsync()).Select(log => log.Hash));

        await host.RecordAsync(1);
        Assert.Equal(count + 1, (await host.VerifyAsync()).Checked);
    }

    private const string Unseal = "Sequence = NULL, PreviousHash = NULL, Hash = NULL, HashKeyId = NULL";

    private async Task AssertNothingIsSealedAsync(int unsealed)
    {
        var before = await host.LogsAsync();

        Assert.Equal(0, await host.BackfillAsync());

        Assert.Equivalent(before, await host.LogsAsync(), strict: true);
        Assert.Equal(unsealed, before.Count(log => log.Hash is null));
        Assert.DoesNotContain(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_CHAIN_BACKFILLED"));

        var warning = Assert.Single(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_CHAIN_UNSEALED_ROWS"));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Equal($"AUDIT_CHAIN_UNSEALED_ROWS count={unsealed}", warning.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(60 * 24 * 365 * 5)]
    public async Task Backfill_WithAChain_NeverSealsInsertedRecords(int minute)
    {
        await host.RecordAsync(3);
        await InsertAsync(Unsealed(minute, "forged 1"), Unsealed(minute, "forged 2"));

        await AssertNothingIsSealedAsync(2);
        await AssertBrokenAsync(4, AuditIntegrityReasons.SequenceGap);
    }

    [Fact]
    public async Task Backfill_WhenRecordsAreRewrittenAndUnsealed_KeepsTheChainBroken()
    {
        await host.RecordAsync(6);
        await host.TamperAsync(
            $"UPDATE AuditLogs SET ActorEmail = 'forged@example.test', Details = 'forged' WHERE Sequence = 4; UPDATE AuditLogs SET {Unseal} WHERE Sequence >= 4");

        await AssertNothingIsSealedAsync(3);
        await AssertBrokenAsync(4, AuditIntegrityReasons.SequenceGap);

        await host.RecordAsync(1);
        Assert.False((await host.VerifyAsync()).Verified);
    }

    [Fact]
    public async Task Backfill_WhenOnlyTheHashIsRemoved_KeepsTheChainBroken()
    {
        await host.RecordAsync(3);
        await host.TamperAsync("UPDATE AuditLogs SET Details = 'forged', Hash = NULL WHERE Sequence = 2");

        await AssertNothingIsSealedAsync(1);
        await AssertBrokenAsync(2, AuditIntegrityReasons.HashMismatch);
    }

    [Fact]
    public async Task Backfill_WithACompleteChain_LogsNothing()
    {
        await host.RecordAsync(2);

        Assert.Equal(0, await host.BackfillAsync());

        Assert.DoesNotContain(host.Logs.Logs, log => log.Message.StartsWith("AUDIT_CHAIN"));
        Assert.True((await host.VerifyAsync()).Verified);
    }

    [Fact]
    public async Task HostedService_UpdatesTheStateAndLogsTheBrokenChain()
    {
        await host.RecordAsync(3);
        await host.TamperAsync("UPDATE AuditLogs SET Succeeded = 0 WHERE Sequence = 2");
        Assert.Null(host.Health.GetStatus().Integrity.Verified);

        using var service = new AuditIntegrityHostedService(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuditSettings { VerifyIntervalMinutes = 60 }),
            TimeProvider.System,
            NullLogger<AuditIntegrityHostedService>.Instance);

        await service.StartAsync(CancellationToken.None);

        for (var attempt = 0; attempt < 100 && host.Health.GetStatus().Integrity.Verified is null; attempt++)
        {
            await Task.Delay(50);
        }

        await service.StopAsync(CancellationToken.None);

        var integrity = host.Health.GetStatus().Integrity;
        Assert.Equal((false, 2L), (integrity.Verified, integrity.FirstBrokenSequence));
        Assert.Single(host.Logs.Logs, log => log.Message == "AUDIT_INTEGRITY_BROKEN sequence=2 reason=hash_mismatch");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(60, 1)]
    public async Task HostedService_RespectsTheIntervalAndSurvivesFailures(int interval, int expectedCalls)
    {
        var verifier = new Mock<IAuditIntegrityVerifier>();
        verifier.Setup(item => item.VerifyAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("private"));
        using var logs = new CapturingLoggerProvider();
        using var loggerFactory = new LoggerFactory([logs]);
        await using var provider = new ServiceCollection().AddScoped(_ => verifier.Object).BuildServiceProvider();
        using var service = new AuditIntegrityHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuditSettings { VerifyIntervalMinutes = interval }),
            TimeProvider.System,
            loggerFactory.CreateLogger<AuditIntegrityHostedService>());

        await service.StartAsync(CancellationToken.None);

        for (var attempt = 0; attempt < 100 && logs.Logs.Count < expectedCalls; attempt++)
        {
            await Task.Delay(20);
        }

        await Task.Delay(50);
        Assert.Equal(interval == 0, service.ExecuteTask!.IsCompleted);
        Assert.Equal(
            Enumerable.Repeat("AUDIT_VERIFICATION_FAILED exception=InvalidOperationException", expectedCalls),
            logs.Logs.Select(log => log.Message));

        await service.StopAsync(CancellationToken.None);
        verifier.Verify(item => item.VerifyAsync(It.IsAny<CancellationToken>()), Times.Exactly(expectedCalls));
    }
}
