using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace IdentityHub.Tests;

public sealed class RevokeRefreshTokensForCookieDeliveryMigrationTests : IDisposable
{
    private const string Previous = "20261216182629_HashRefreshTokens";
    private const string Target = "20261221120000_RevokeRefreshTokensForCookieDelivery";

    private readonly string path = Path.Combine(Path.GetTempPath(), $"identityhub-cookie-{Guid.NewGuid():N}.db");
    private readonly SqliteConnection connection;

    public RevokeRefreshTokensForCookieDeliveryMigrationTests()
    {
        connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
    }

    public void Dispose()
    {
        connection.Dispose();
        SqliteConnection.ClearAllPools();

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private async Task<List<string>> DumpAsync(string table, string order)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {table} ORDER BY {order}";
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            var values = new List<string>();

            for (var index = 0; index < reader.FieldCount; index++)
            {
                values.Add($"{reader.GetName(index)}={(reader.IsDBNull(index) ? "<null>" : reader.GetValue(index))}");
            }

            rows.Add(string.Join('|', values));
        }

        return rows;
    }

    private static List<string> Without(List<string> rows, params string[] columns) =>
        rows.Select(row => string.Join('|', row.Split('|')
            .Where(cell => !columns.Any(column => cell.StartsWith(column + "=", StringComparison.Ordinal)))))
            .ToList();

    [Fact]
    public async Task Up_RevokesEveryActiveTokenBumpsEveryTokenVersionAndChangesNothingElse()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(Previous);
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                    PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed,
                    TwoFactorEnabled, LockoutEnabled, AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES
                    ('user-1', 'One', 'one@test', 'ONE@TEST', 'one@test', 'ONE@TEST', 1,
                     'hash-1', 'stamp-1', 'concurrency-1', 0, 0, 1, 0, 0, 3),
                    ('user-2', 'Two', 'two@test', 'TWO@TEST', 'two@test', 'TWO@TEST', 1,
                     'hash-2', 'stamp-2', 'concurrency-2', 0, 1, 1, 2, 1, 0);
                INSERT INTO RefreshTokens (
                    Id, UserId, TokenHash, CreatedAt, ExpiresAt, RevokedAt, ReplacedByTokenId, ReplacedAt,
                    IpAddress, LastUsedAt, SessionId, UserAgent)
                VALUES
                    ('11111111-1111-1111-1111-111111111111', 'user-1', 'hash-active', '2026-01-01', '2030-01-01',
                     NULL, NULL, NULL, '203.0.113.9', '2026-01-02', '22222222-2222-2222-2222-222222222222', 'agent'),
                    ('33333333-3333-3333-3333-333333333333', 'user-2', 'hash-revoked', '2026-01-01', '2030-01-01',
                     '2026-02-01 10:00:00', NULL, NULL, NULL, '2026-01-02', '44444444-4444-4444-4444-444444444444', NULL);
                INSERT INTO AuditLogs (
                    Id, Action, ActorUserId, OccurredAt, Succeeded, Sequence, Hash, PreviousHash, HashKeyId, HashVersion)
                VALUES
                    ('55555555-5555-5555-5555-555555555555', 'LoginSucceeded', 'user-1', '2026-01-01', 1, 1,
                     'hash-a', NULL, 'key-1', 1),
                    ('66666666-6666-6666-6666-666666666666', 'TokenRefreshed', 'user-1', '2026-01-02', 1, 2,
                     'hash-b', 'hash-a', 'key-1', 1);
                """);
        }

        var usersBefore = await DumpAsync("AspNetUsers", "Id");
        var tokensBefore = await DumpAsync("RefreshTokens", "Id");
        var auditBefore = await DumpAsync("AuditLogs", "Id");

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(Target);
        }

        var usersAfter = await DumpAsync("AspNetUsers", "Id");
        var tokensAfter = await DumpAsync("RefreshTokens", "Id");

        Assert.Equal(Without(usersBefore, "TokenVersion"), Without(usersAfter, "TokenVersion"));
        Assert.Contains("TokenVersion=4", usersAfter[0], StringComparison.Ordinal);
        Assert.Contains("TokenVersion=1", usersAfter[1], StringComparison.Ordinal);

        Assert.Equal(Without(tokensBefore, "RevokedAt"), Without(tokensAfter, "RevokedAt"));
        Assert.DoesNotContain("RevokedAt=<null>", tokensAfter[0], StringComparison.Ordinal);
        Assert.Contains("RevokedAt=2026-02-01 10:00:00", tokensAfter[1], StringComparison.Ordinal);
        Assert.Equal(2, auditBefore.Count);
        Assert.Equal(auditBefore, await DumpAsync("AuditLogs", "Id"));
    }

    [Fact]
    public async Task Migration_IsDataOnlyAndItsDownChangesNothing()
    {
        await using var context = CreateContext();
        var migrator = context.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        await context.Database.MigrateAsync(Previous);

        var up = migrator.GenerateScript(Previous, Target);
        var down = migrator.GenerateScript(Target, Previous);

        Assert.DoesNotContain("CREATE TABLE", up, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ALTER TABLE", up, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP", up, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UPDATE RefreshTokens", up, StringComparison.Ordinal);
        Assert.Contains("UPDATE AspNetUsers", up, StringComparison.Ordinal);
        Assert.DoesNotContain("UPDATE", down, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CREATE TABLE", down, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(context.Database.GetPendingMigrations().Except(context.Database.GetMigrations()));
        Assert.Equal(Target, context.Database.GetMigrations().Last());
    }
}
