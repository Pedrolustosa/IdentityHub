using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IdentityHub.Tests;

public sealed class HashRefreshTokensMigrationTests : IDisposable
{
    private const string Previous = "20261215213809_AddTokenVersion";
    private const string Target = "20261216182629_HashRefreshTokens";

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

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                .Select(index => reader.IsDBNull(index) ? "<null>" : reader.GetValue(index).ToString())));
        }

        return rows;
    }

    private Task<List<string>> ShapeAsync() =>
        QueryAsync(
            """
            SELECT 'column:' || name || ':' || type || ':' || "notnull" || ':' || pk FROM pragma_table_info('RefreshTokens')
            UNION ALL
            SELECT 'index:' || il.name || ':' || il."unique" || ':' || ii.name
            FROM pragma_index_list('RefreshTokens') AS il, pragma_index_info(il.name) AS ii
            UNION ALL
            SELECT 'other:' || name FROM sqlite_master WHERE tbl_name <> 'RefreshTokens' AND name NOT LIKE 'sqlite_%'
            ORDER BY 1
            """);

    private async Task SeedTargetAsync()
    {
        await using var context = CreateContext();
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
                 'hash-2', 'stamp-2', 'concurrency-2', 0, 0, 1, 0, 0, 0);
            INSERT INTO RefreshTokens (
                Id, UserId, TokenHash, CreatedAt, ExpiresAt, RevokedAt, ReplacedByTokenId, ReplacedAt,
                IpAddress, LastUsedAt, SessionId, UserAgent)
            VALUES
                ('11111111-1111-1111-1111-111111111111', 'user-1', 'digest-one', '2026-01-01', '2030-01-01',
                 NULL, NULL, NULL, '203.0.113.9', '2026-01-02', '22222222-2222-2222-2222-222222222222', 'agent'),
                ('33333333-3333-3333-3333-333333333333', 'user-1', 'digest-two', '2026-01-01', '2030-01-01',
                 NULL, '11111111-1111-1111-1111-111111111111', '2026-01-03', NULL, '2026-01-02',
                 '22222222-2222-2222-2222-222222222222', NULL),
                ('55555555-5555-5555-5555-555555555555', 'user-2', 'digest-three', '2026-01-01', '2030-01-01',
                 '2026-02-01 10:00:00', NULL, NULL, NULL, '2026-01-02', '66666666-6666-6666-6666-666666666666', NULL);
            """);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Down_RestoresThePreviousShapeRevokesEveryTokenAndCanBeAppliedAgain(bool withData)
    {
        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(Previous);
        }

        var previousShape = await ShapeAsync();

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(Target);
        }

        var targetShape = await ShapeAsync();

        if (withData)
        {
            await SeedTargetAsync();
        }

        var kept = "Id, UserId, SessionId, CreatedAt, ExpiresAt, LastUsedAt, IpAddress, UserAgent";
        var keptBefore = await QueryAsync($"SELECT {kept} FROM RefreshTokens ORDER BY Id");
        var usersBefore = await QueryAsync("SELECT * FROM AspNetUsers ORDER BY Id");

        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(Previous);
        }

        Assert.Equal(previousShape, await ShapeAsync());
        Assert.Equal(keptBefore, await QueryAsync($"SELECT {kept} FROM RefreshTokens ORDER BY Id"));
        Assert.Equal(usersBefore, await QueryAsync("SELECT * FROM AspNetUsers ORDER BY Id"));
        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE RevokedAt IS NULL"));
        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE ReplacedByToken IS NOT NULL"));
        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE Token NOT LIKE 'revoked:%' OR length(Token) <> 72"));
        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE Token LIKE '%digest%'"));

        if (withData)
        {
            Assert.Equal(["55555555-5555-5555-5555-555555555555|2026-02-01 10:00:00"],
                await QueryAsync("SELECT Id, RevokedAt FROM RefreshTokens WHERE RevokedAt = '2026-02-01 10:00:00'"));
            Assert.Equal(3, (await QueryAsync("SELECT DISTINCT Token FROM RefreshTokens")).Count);
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync(Target);
        }

        Assert.Equal(targetShape, await ShapeAsync());
        Assert.Equal(keptBefore, await QueryAsync($"SELECT {kept} FROM RefreshTokens ORDER BY Id"));
        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE RevokedAt IS NULL"));
    }

    [Fact]
    public async Task Down_RevokesTheRowsAfterTheColumnIsBackAndBeforeTheUniqueIndex()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync(Target);
        var down = context.GetService<IMigrator>().GenerateScript(Target, Previous);

        var update = down.IndexOf("UPDATE RefreshTokens", StringComparison.Ordinal);
        var index = down.IndexOf("CREATE UNIQUE INDEX \"IX_RefreshTokens_Token\"", StringComparison.Ordinal);
        var lastColumn = down.LastIndexOf("ADD \"Token\"", StringComparison.Ordinal);

        Assert.True(update > 0, "The Down script revokes the rows");
        Assert.True(lastColumn >= 0 && lastColumn < update, "The Token column exists before the update");
        Assert.True(update < index, "The rows get distinct values before the unique index");
        Assert.DoesNotContain("UPDATE AspNetUsers", down, StringComparison.Ordinal);
    }

    private sealed class TokenRow
    {
        public string TokenHash { get; set; } = string.Empty;
        public string? RevokedAt { get; set; }
        public string? ReplacedByTokenId { get; set; }
    }
}
