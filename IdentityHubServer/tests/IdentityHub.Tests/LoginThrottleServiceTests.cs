using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public sealed class LoginThrottleServiceTests : IDisposable
{
    private const string Previous = "20261221120000_RevokeRefreshTokensForCookieDelivery";
    private const string Target = "20261222015028_AddLoginThrottles";
    private const string Identifier = "Owner@Example.Test";
    private const string OriginA = "203.0.113.10";
    private const string OriginB = "198.51.100.20";

    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-throttle-{Guid.NewGuid():N}");
    private readonly string path;
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
    private readonly LoginThrottleKey key;
    private readonly LoginThrottleOptions options = new();

    public LoginThrottleServiceTests()
    {
        Directory.CreateDirectory(root);
        path = Path.Combine(root, "throttle.db");
        key = new LoginThrottleKey(new EphemeralDataProtectionProvider(), new DataProtectionPaths(root));
        using var context = CreateContext();
        context.GetService<IMigrator>().Migrate(Target);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path};Default Timeout=30").Options);

    private LoginThrottleService CreateService(AppDbContext context, string origin = OriginA) =>
        new(context, key, new FixedOrigin(origin), Options.Create(options), time, TestMetrics.None);

    private async Task<LoginThrottleFailure> FailAsync(string origin = OriginA, LoginThrottleSubject? subject = null)
    {
        await using var context = CreateContext();
        return await CreateService(context, origin)
            .RecordFailureAsync(subject ?? LoginThrottleSubject.ForIdentifier(Identifier));
    }

    private async Task<TimeSpan?> BlockAsync(string origin = OriginA, LoginThrottleSubject? subject = null)
    {
        await using var context = CreateContext();
        return await CreateService(context, origin).GetBlockAsync(subject ?? LoginThrottleSubject.ForIdentifier(Identifier));
    }

    private async Task<LoginThrottleFailure> FailUntilBlockedAsync(string origin = OriginA)
    {
        for (var attempt = 1; attempt < options.MaxFailures; attempt++)
        {
            Assert.False((await FailAsync(origin)).BlockedNow);
        }

        return await FailAsync(origin);
    }

    [Fact]
    public async Task FiveFailures_BlockOnlyThatOrigin()
    {
        var blocked = await FailUntilBlockedAsync();

        Assert.True(blocked.BlockedNow);
        Assert.Equal(TimeSpan.FromMinutes(1), blocked.BlockedFor);
        Assert.Equal(TimeSpan.FromMinutes(1), await BlockAsync());
        Assert.Null(await BlockAsync(OriginB));
        Assert.Null(await BlockAsync(OriginA, LoginThrottleSubject.ForIdentifier("someone-else@example.test")));
    }

    [Fact]
    public async Task Identifier_IsNormalizedBeforeHashing()
    {
        await FailUntilBlockedAsync();

        Assert.NotNull(await BlockAsync(OriginA, LoginThrottleSubject.ForIdentifier("  owner@EXAMPLE.test ")));
    }

    [Fact]
    public async Task RepeatedBlocks_GrowOneFiveFifteenThirtyAndStayAtThirty()
    {
        TimeSpan[] expected =
        [
            TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15),
            TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(30)
        ];

        foreach (var duration in expected)
        {
            var blocked = await FailUntilBlockedAsync();
            Assert.Equal(duration, blocked.BlockedFor);
            Assert.Equal(duration, await BlockAsync());
            time.Advance(duration + TimeSpan.FromSeconds(1));
            Assert.Null(await BlockAsync());
        }
    }

    [Fact]
    public async Task EscalationResets_AfterResetAfterWithoutFailures()
    {
        await FailUntilBlockedAsync();
        time.Advance(TimeSpan.FromMinutes(1) + options.ResetAfter);

        Assert.Equal(TimeSpan.FromMinutes(1), (await FailUntilBlockedAsync()).BlockedFor);
    }

    [Fact]
    public async Task Success_ResetsThatOriginButNotOthers()
    {
        await FailUntilBlockedAsync(OriginA);
        await FailUntilBlockedAsync(OriginB);
        time.Advance(TimeSpan.FromMinutes(2));

        await using (var context = CreateContext())
        {
            await CreateService(context, OriginA).RecordSuccessAsync(LoginThrottleSubject.ForIdentifier(Identifier));
        }

        Assert.Equal(TimeSpan.FromMinutes(1), (await FailUntilBlockedAsync(OriginA)).BlockedFor);
        Assert.Equal(TimeSpan.FromMinutes(5), (await FailUntilBlockedAsync(OriginB)).BlockedFor);
    }

    [Fact]
    public async Task FailuresOutsideTheWindow_StartANewCount()
    {
        for (var attempt = 1; attempt < options.MaxFailures; attempt++)
        {
            await FailAsync();
        }

        time.Advance(options.Window + TimeSpan.FromSeconds(1));

        for (var attempt = 1; attempt < options.MaxFailures; attempt++)
        {
            Assert.False((await FailAsync()).BlockedNow);
        }

        Assert.Null(await BlockAsync());
    }

    [Fact]
    public async Task UserSubjects_AreKeptApartFromIdentifiers()
    {
        var user = LoginThrottleSubject.ForUser("user-1");

        for (var attempt = 1; attempt < options.MaxFailures; attempt++)
        {
            await FailAsync(OriginA, user);
        }

        Assert.True((await FailAsync(OriginA, user)).BlockedNow);
        Assert.NotNull(await BlockAsync(OriginA, user));
        Assert.Null(await BlockAsync());
    }

    [Fact]
    public async Task ConcurrentFailures_AreAllCounted()
    {
        options.MaxFailures = 1000;

        await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => FailAsync())));

        await using var context = CreateContext();
        Assert.Equal(40, (await context.LoginThrottles.SingleAsync()).Failures);
    }

    [Fact]
    public async Task ConcurrentFailuresAtTheLimit_LockExactlyOnce()
    {
        for (var attempt = 1; attempt < options.MaxFailures; attempt++)
        {
            await FailAsync();
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => FailAsync())));

        Assert.Single(results, result => result.BlockedNow);
    }

    [Fact]
    public async Task StoredRows_HoldOnlyAKeyedHash()
    {
        await FailUntilBlockedAsync();
        await FailAsync(OriginA, LoginThrottleSubject.ForUser("user-1"));

        await using var context = CreateContext();
        var rows = await context.LoginThrottles.AsNoTracking().ToListAsync();
        var serialized = JsonSerializer.Serialize(rows);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Matches("^[0-9a-f]{64}$", row.KeyHash));
        Assert.DoesNotContain(Identifier, serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(OriginA, serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("user-1", serialized, StringComparison.Ordinal);
    }

    [Fact]
    public void HashKey_SurvivesARestartWithTheSameKeyRing()
    {
        var provider = new EphemeralDataProtectionProvider();
        var paths = new DataProtectionPaths(root);
        var first = new LoginThrottleKey(provider, paths).Hash("value");

        Assert.Equal(first, new LoginThrottleKey(provider, paths).Hash("value"));
        Assert.True(File.Exists(Path.Combine(root, LoginThrottleKey.FileName)));
        Assert.NotEqual(first, new LoginThrottleKey(new EphemeralDataProtectionProvider(), paths).Hash("value"));
    }

    [Fact]
    public async Task DeleteStale_RemovesOldEntriesAndKeepsActiveBlocks()
    {
        await FailAsync(OriginB);
        time.Advance(options.Window + TimeSpan.FromMinutes(1));
        await FailUntilBlockedAsync();

        await using (var context = CreateContext())
        {
            Assert.Equal(1, await CreateService(context).DeleteStaleAsync());
        }

        Assert.NotNull(await BlockAsync());
        time.Advance(TimeSpan.FromMinutes(1) + options.ResetAfter + TimeSpan.FromSeconds(1));

        await using (var context = CreateContext())
        {
            Assert.Equal(1, await CreateService(context).DeleteStaleAsync());
            Assert.Empty(await context.LoginThrottles.ToListAsync());
        }
    }

    [Fact]
    public async Task Migration_CreatesOnlyTheTableAndItsDownRestoresTheSchema()
    {
        await using var context = CreateContext();
        var migrator = context.GetService<IMigrator>();
        var up = migrator.GenerateScript(Previous, Target);
        var down = migrator.GenerateScript(Target, Previous);

        Assert.Contains("CREATE TABLE \"LoginThrottles\"", up, StringComparison.Ordinal);
        Assert.DoesNotContain("INSERT INTO \"LoginThrottles\"", up, StringComparison.Ordinal);
        Assert.DoesNotContain("UPDATE ", up, StringComparison.Ordinal);
        Assert.DoesNotContain("ef_temp", up + down, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DROP TABLE \"LoginThrottles\"", down, StringComparison.Ordinal);
        Assert.DoesNotContain("UPDATE ", down, StringComparison.Ordinal);
        Assert.DoesNotContain("CREATE", down, StringComparison.OrdinalIgnoreCase);

        await migrator.MigrateAsync(Previous);
        var before = await SchemaAsync(context);
        await migrator.MigrateAsync(Target);
        Assert.Contains("LoginThrottles", await SchemaAsync(context));
        await migrator.MigrateAsync(Previous);

        Assert.Equal(before, await SchemaAsync(context));
        Assert.DoesNotContain("LoginThrottles", before);
    }

    private static async Task<string> SchemaAsync(AppDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT group_concat(sql, ';') FROM (SELECT sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY name)";
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private sealed class FixedOrigin(string value) : IClientOrigin
    {
        public string PartitionKey => value;
    }
}
