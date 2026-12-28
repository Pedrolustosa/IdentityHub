using IdentityHub.Api.Configuration;
using IdentityHub.Application.Common;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public sealed class AuditChainSealTests : IDisposable
{
    private const string Forged = "forged-details";
    private const string UnsealAll =
        "UPDATE AuditLogs SET Sequence = NULL, PreviousHash = NULL, Hash = NULL, HashKeyId = NULL;";

    private readonly TemporaryFolder folder = new();
    private readonly string integrityKey = TestSecrets.NewJwtKey();

    public void Dispose() => folder.Dispose();

    private AuditTestHost Open(bool? seal = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={folder.Combine("test.db")}",
            ["Audit:IntegrityKey"] = integrityKey
        };

        if (seal is not null)
        {
            settings[AuditTestHost.SealExistingOnStartup] = seal.ToString();
        }

        return new AuditTestHost(settings);
    }

    private async Task<(AuditVerificationResponse Verification, List<AuditLog> Entries)> StartAsync(
        bool? seal, params string[] expectedWarnings)
    {
        using var host = Open(seal);
        await host.StartApiAsync();

        var chainLogs = host.Logs.Logs.Where(log => log.Message.StartsWith("AUDIT_CHAIN")).ToList();
        Assert.Equal(expectedWarnings, chainLogs.Select(log => log.Message));
        Assert.All(chainLogs, log => Assert.Equal(LogLevel.Warning, log.Level));

        return (await host.VerifyAsync(), await host.LogsAsync());
    }

    private async Task SeedEntriesFromBeforeTheChainAsync(int count)
    {
        using var host = Open();
        await host.QueryAsync(context =>
        {
            context.AuditLogs.AddRange(Enumerable.Range(0, count).Select(index => new AuditLog
            {
                Id = Guid.NewGuid(),
                OccurredAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(index),
                Action = AuditAction.LoginSuccess,
                ActorEmail = "old@example.test",
                Details = $"old {index}",
                Succeeded = true
            }));

            return context.SaveChangesAsync();
        });
    }

    private async Task RewriteEntry16AndUnsealEveryEntryAsync()
    {
        using var host = Open();
        await host.StartApiAsync();
        await host.RecordAsync(29);
        Assert.Equal((true, 30L), ((await host.VerifyAsync()).Verified, (await host.LogsAsync()).Count));

        await host.TamperAsync($"UPDATE AuditLogs SET Details = '{Forged}' WHERE Sequence = 16; {UnsealAll}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public async Task Startup_WithAnEmptyTable_LogsNothingAndSealsTheFirstEvent(bool? seal)
    {
        var (verification, entries) = await StartAsync(seal);

        Assert.Equal((true, 1L), (verification.Verified, verification.Checked));
        Assert.Equal(1, Assert.Single(entries).Sequence);
        Assert.NotNull(entries[0].Hash);
    }

    [Fact]
    public async Task Backfill_ByDefault_NeverSealsAndTheCheckFailsFromTheFirstEntry()
    {
        await SeedEntriesFromBeforeTheChainAsync(3);
        using var host = Open();

        for (var run = 1; run <= 2; run++)
        {
            Assert.Equal(0, await host.BackfillAsync());
            Assert.All(await host.LogsAsync(), log => Assert.Null(log.Hash));

            var warnings = host.Logs.Logs.Where(log => log.Message.StartsWith("AUDIT_CHAIN")).ToList();
            Assert.Equal(Enumerable.Repeat("AUDIT_CHAIN_MISSING count=3", run), warnings.Select(log => log.Message));
            Assert.Equal(
                new AuditVerificationResponse(false, 0, 1, AuditIntegrityReasons.SequenceGap), await host.VerifyAsync());
        }
    }

    [Fact]
    public async Task Startup_ByDefault_KeepsFailingAfterNewEventsAreSealed()
    {
        await SeedEntriesFromBeforeTheChainAsync(3);

        var (first, _) = await StartAsync(null, "AUDIT_CHAIN_MISSING count=3");
        var (second, entries) = await StartAsync(null, "AUDIT_CHAIN_UNSEALED_ROWS count=3");

        Assert.Equal((false, AuditIntegrityReasons.SequenceGap), (first.Verified, first.Reason));
        Assert.Equal((false, AuditIntegrityReasons.SequenceGap), (second.Verified, second.Reason));
        Assert.Equal(3, entries.Count(log => log.Hash is null));
    }

    [Fact]
    public async Task Startup_WithTheOption_SealsOnceAndTheNextStartChangesNothing()
    {
        await SeedEntriesFromBeforeTheChainAsync(3);

        var (first, before) = await StartAsync(true, "AUDIT_CHAIN_BACKFILLED count=3");
        var (second, after) = await StartAsync(true);

        Assert.Equal((true, 4L), (first.Verified, first.Checked));
        Assert.Equal((true, 4L), (second.Verified, second.Checked));
        Assert.Equal(["old 0", "old 1", "old 2"], before.Take(3).Select(log => log.Details));
        Assert.Equal(before.Select(log => log.Hash), after.Select(log => log.Hash));
    }

    [Fact]
    public async Task Startup_WhenEveryHashIsRemovedFromAChain_FailsTheCheckByDefault()
    {
        await RewriteEntry16AndUnsealEveryEntryAsync();

        var (verification, entries) = await StartAsync(null, "AUDIT_CHAIN_MISSING count=30");

        Assert.Equal(new AuditVerificationResponse(false, 0, 1, AuditIntegrityReasons.SequenceGap), verification);
        Assert.All(entries, log => Assert.Null(log.Hash));
    }

    [Fact]
    public async Task KnownLimit_WithTheOptionLeftOn_AChainWithEveryHashRemovedIsSealedAgain()
    {
        await RewriteEntry16AndUnsealEveryEntryAsync();

        var (verification, entries) = await StartAsync(true, "AUDIT_CHAIN_BACKFILLED count=30");

        Assert.Equal((true, 30L), (verification.Verified, verification.Checked));
        Assert.Single(entries, log => log.Details == Forged);
    }

    [Fact]
    public async Task Startup_WithSealedAndUnsealedEntries_SealsNothingEvenWithTheOption()
    {
        await SeedEntriesFromBeforeTheChainAsync(3);
        await StartAsync(null, "AUDIT_CHAIN_MISSING count=3");

        var (verification, entries) = await StartAsync(true, "AUDIT_CHAIN_UNSEALED_ROWS count=3");

        Assert.False(verification.Verified);
        Assert.Equal(3, entries.Count(log => log.Hash is null));
    }

    [Fact]
    public void SealOption_LeftOnOutsideDevelopment_RaisesAStartupWarning()
    {
        static IReadOnlyList<string> Collect(string? value, bool isDevelopment) => StartupWarnings.Collect(
            new ConfigurationBuilder()
                .AddInMemoryCollection([new(StartupSecurityValidator.SealExistingOnStartupKey, value)])
                .Build(),
            isDevelopment);

        Assert.Equal([StartupWarnings.AuditChainSealEnabled], Collect("true", isDevelopment: false));
        Assert.StartsWith("AUDIT_CHAIN_SEAL_ENABLED ", StartupWarnings.AuditChainSealEnabled);
        Assert.Empty(Collect("true", isDevelopment: true));
        Assert.Empty(Collect("false", isDevelopment: false));
        Assert.Empty(Collect(null, isDevelopment: false));
    }
}
