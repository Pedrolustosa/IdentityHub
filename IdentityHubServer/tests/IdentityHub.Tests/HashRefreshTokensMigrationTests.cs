using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class HashRefreshTokensMigrationTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"identityhub-hash-{Guid.NewGuid():N}.db");
    private readonly SqliteConnection connection;

    public HashRefreshTokensMigrationTests()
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

    [Fact]
    public async Task HashRefreshTokens_RevokesTokensBumpsTokenVersionAndDropsPlaintextColumns()
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync("20261215213809_AddTokenVersion");
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                    PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed,
                    TwoFactorEnabled, LockoutEnabled, AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES (
                    'user-1', 'User', 'user@test', 'USER@TEST', 'user@test', 'USER@TEST', 1,
                    'hash', 'stamp', 'concurrency', 0, 0, 1, 0, 0, 3);
                INSERT INTO RefreshTokens (
                    Id, UserId, Token, CreatedAt, ExpiresAt, RevokedAt, ReplacedByToken,
                    IpAddress, LastUsedAt, SessionId, UserAgent)
                VALUES (
                    '11111111-1111-1111-1111-111111111111', 'user-1', 'plaintext-refresh-token',
                    '2026-01-01', '2030-01-01', NULL, 'successor-plaintext',
                    '203.0.113.9', '2026-01-01', '22222222-2222-2222-2222-222222222222', 'agent');
                """);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync("20261216182629_HashRefreshTokens");
        }

        await using (var context = CreateContext())
        {
            var columns = await context.Database
                .SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('RefreshTokens')")
                .ToListAsync();

            Assert.DoesNotContain("Token", columns);
            Assert.DoesNotContain("ReplacedByToken", columns);
            Assert.Contains("TokenHash", columns);
            Assert.Contains("ReplacedByTokenId", columns);
            Assert.Contains("ReplacedAt", columns);

            var token = await context.Database
                .SqlQueryRaw<TokenRow>(
                    """
                    SELECT TokenHash AS TokenHash, RevokedAt AS RevokedAt, ReplacedByTokenId AS ReplacedByTokenId
                    FROM RefreshTokens
                    """)
                .SingleAsync();

            Assert.NotNull(token.RevokedAt);
            Assert.Null(token.ReplacedByTokenId);
            Assert.NotEqual("plaintext-refresh-token", token.TokenHash);
            Assert.DoesNotContain("plaintext-refresh-token", token.TokenHash);
            Assert.DoesNotContain("successor-plaintext", token.TokenHash);

            var version = await context.Database
                .SqlQueryRaw<int>("SELECT TokenVersion AS Value FROM AspNetUsers WHERE Id = 'user-1'")
                .SingleAsync();

            Assert.Equal(4, version);
        }
    }

    private sealed class TokenRow
    {
        public string TokenHash { get; set; } = string.Empty;
        public string? RevokedAt { get; set; }
        public string? ReplacedByTokenId { get; set; }
    }
}
