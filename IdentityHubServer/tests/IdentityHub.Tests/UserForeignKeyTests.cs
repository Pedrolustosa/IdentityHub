using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IdentityHub.Tests;

public sealed class UserForeignKeyTests : IDisposable
{
    private const string Previous = "20261222015028_AddLoginThrottles";
    private const string CleanUp = "20261222031742_RemoveOrphanedUserRecords";
    private const string Target = "20261222031805_AddUserForeignKeys";
    private static readonly string[] Tables = ["RefreshTokens", "ApiKeys", "AccessRequests"];

    private readonly string path = Path.Combine(Path.GetTempPath(), $"identityhub-fk-{Guid.NewGuid():N}.db");
    private readonly SqliteConnection connection;

    public UserForeignKeyTests()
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

    private async Task MigrateToLatestAsync()
    {
        await using var context = CreateContext();
        await MigrateAsync(context.Database.GetMigrations().Last());
    }

    private async Task MigrateAsync(string migration)
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(migration);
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

    private async Task<List<string>> ShapeAsync(string table, bool withForeignKeys)
    {
        var shape = await QueryAsync(
            $"""
            SELECT 'column:' || name || ':' || type || ':' || "notnull" || ':' || pk || ':' || quote(dflt_value)
            FROM pragma_table_info('{table}')
            UNION ALL
            SELECT 'index:' || il.name || ':' || il."unique" || ':' || ii.seqno || ':' || ii.name
            FROM pragma_index_list('{table}') AS il, pragma_index_info(il.name) AS ii
            ORDER BY 1
            """);

        if (withForeignKeys)
        {
            shape.AddRange(await QueryAsync(
                $"""
                SELECT 'fk:' || "from" || '->' || "table" || '.' || "to" || ':' || on_delete
                FROM pragma_foreign_key_list('{table}') ORDER BY 1
                """));
        }

        return shape;
    }

    private async Task<List<string>> RowsAsync(string table, string where = "1 = 1")
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {table} WHERE {where} ORDER BY Id";
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                .Select(index => $"{reader.GetName(index)}={(reader.IsDBNull(index) ? "<null>" : reader.GetValue(index))}")
                .Order(StringComparer.Ordinal)));
        }

        return rows;
    }

    private async Task SeedAsync(bool withOrphans = true)
    {
        await using var context = CreateContext();
        if (!withOrphans)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                    AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES ('owner', 'Owner', 1, 0, 0, 1, 0, 0, 0), ('decider', 'Decider', 1, 0, 0, 1, 0, 0, 0);
                INSERT INTO AccessRequests (
                    Id, RequesterId, RequesterEmail, RoleId, RoleName, RequestedHours, Reason, Status, CreatedAt,
                    DeciderId, DeciderEmail, DecidedAt)
                VALUES
                    ('40000000-0000-0000-0000-000000000001', 'owner', 'o***@example.test', 'role', 'Role', 2,
                     'valid reason', 'Approved', '2026-01-01', 'decider', 'd***@example.test', '2026-01-02'),
                    ('40000000-0000-0000-0000-000000000002', 'owner', 'o***@example.test', 'role', 'Role', 2,
                     'no decider', 'Denied', '2026-01-01', NULL, 'g***@example.test', '2026-01-02');
                """);
            return;
        }

        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO AspNetUsers (
                Id, FullName, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                AccessFailedCount, MustChangePassword, TokenVersion)
            VALUES ('owner', 'Owner', 1, 0, 0, 1, 0, 0, 0), ('decider', 'Decider', 1, 0, 0, 1, 0, 0, 0);
            INSERT INTO RefreshTokens (Id, UserId, TokenHash, CreatedAt, ExpiresAt, LastUsedAt, SessionId)
            VALUES
                ('10000000-0000-0000-0000-000000000001', 'owner', 'digest-valid', '2026-01-01', '2030-01-01',
                 '2026-01-01', '20000000-0000-0000-0000-000000000001'),
                ('10000000-0000-0000-0000-000000000002', 'gone', 'digest-orphan', '2026-01-01', '2030-01-01',
                 '2026-01-01', '20000000-0000-0000-0000-000000000002');
            INSERT INTO ApiKeys (Id, UserId, Name, Prefix, KeyHash, Scope, CreatedAt)
            VALUES
                ('30000000-0000-0000-0000-000000000001', 'owner', 'valid', 'ihk_a', 'key-valid', 'ReadOnly', '2026-01-01'),
                ('30000000-0000-0000-0000-000000000002', 'gone', 'orphan', 'ihk_b', 'key-orphan', 'ReadOnly', '2026-01-01');
            INSERT INTO AccessRequests (
                Id, RequesterId, RequesterEmail, RoleId, RoleName, RequestedHours, Reason, Status, CreatedAt,
                DeciderId, DeciderEmail, DecidedAt)
            VALUES
                ('40000000-0000-0000-0000-000000000001', 'owner', 'o***@example.test', 'role', 'Role', 2,
                 'valid reason', 'Approved', '2026-01-01', 'decider', 'd***@example.test', '2026-01-02'),
                ('40000000-0000-0000-0000-000000000002', 'owner', 'o***@example.test', 'role', 'Role', 2,
                 'decider gone', 'Denied', '2026-01-01', 'gone', 'g***@example.test', '2026-01-02'),
                ('40000000-0000-0000-0000-000000000003', 'gone', 'g***@example.test', 'role', 'Role', 2,
                 'requester gone', 'Pending', '2026-01-01', NULL, NULL, NULL);
            """);
    }

    [Fact]
    public async Task Migrations_RemoveOnlyOrphansKeepEveryValidRowAndTheirDownRestoresTheShape()
    {
        await MigrateAsync(Previous);
        await SeedAsync();

        var before = new Dictionary<string, List<string>>();

        foreach (var table in Tables)
        {
            before[table] = await ShapeAsync(table, withForeignKeys: true);
            Assert.DoesNotContain(before[table], item => item.StartsWith("fk:", StringComparison.Ordinal));
        }

        var validTokens = await RowsAsync("RefreshTokens", "UserId = 'owner'");
        var validKeys = await RowsAsync("ApiKeys", "UserId = 'owner'");
        var validRequest = await RowsAsync("AccessRequests", "Id = '40000000-0000-0000-0000-000000000001'");
        var users = await RowsAsync("AspNetUsers");

        await MigrateAsync(Target);

        Assert.Equal(validTokens, await RowsAsync("RefreshTokens"));
        Assert.Equal(validKeys, await RowsAsync("ApiKeys"));
        Assert.Equal(users, await RowsAsync("AspNetUsers"));
        Assert.Equal(
            ["40000000-0000-0000-0000-000000000001", "40000000-0000-0000-0000-000000000002"],
            await QueryAsync("SELECT Id FROM AccessRequests ORDER BY Id"));
        Assert.Equal(validRequest, await RowsAsync("AccessRequests", "Id = '40000000-0000-0000-0000-000000000001'"));
        Assert.Equal(
            ["<null>|g***@example.test|Denied"],
            await QueryAsync(
                "SELECT DeciderId, DeciderEmail, Status FROM AccessRequests WHERE Id = '40000000-0000-0000-0000-000000000002'"));
        Assert.Empty(await QueryAsync("PRAGMA foreign_key_check"));

        Assert.Equal(
            ["fk:UserId->AspNetUsers.Id:CASCADE"],
            (await ShapeAsync("RefreshTokens", withForeignKeys: true)).Where(item => item.StartsWith("fk:", StringComparison.Ordinal)));
        Assert.Equal(
            ["fk:UserId->AspNetUsers.Id:CASCADE"],
            (await ShapeAsync("ApiKeys", withForeignKeys: true)).Where(item => item.StartsWith("fk:", StringComparison.Ordinal)));
        Assert.Equal(
            ["fk:DeciderId->AspNetUsers.Id:RESTRICT", "fk:RequesterId->AspNetUsers.Id:RESTRICT"],
            (await ShapeAsync("AccessRequests", withForeignKeys: true)).Where(item => item.StartsWith("fk:", StringComparison.Ordinal)));
        Assert.Equal(
            before["AccessRequests"].Append("index:IX_AccessRequests_DeciderId:0:0:DeciderId").Order(StringComparer.Ordinal),
            (await ShapeAsync("AccessRequests", withForeignKeys: false)).Order(StringComparer.Ordinal));
        Assert.Equal(before["RefreshTokens"], await ShapeAsync("RefreshTokens", withForeignKeys: false));
        Assert.Equal(before["ApiKeys"], await ShapeAsync("ApiKeys", withForeignKeys: false));

        await MigrateAsync(CleanUp);

        foreach (var table in Tables)
        {
            Assert.Equal(before[table], await ShapeAsync(table, withForeignKeys: true));
        }

        Assert.Equal(validTokens, await RowsAsync("RefreshTokens"));

        await MigrateAsync(Previous);
        Assert.Equal(2, (await QueryAsync("SELECT Id FROM AccessRequests")).Count);
    }

    [Fact]
    public async Task Migrations_WorkOnAnEmptyDatabase()
    {
        await MigrateAsync(Target);
        await MigrateAsync(Previous);
        await MigrateAsync(Target);

        Assert.Empty(await QueryAsync("PRAGMA foreign_key_check"));
    }

    [Fact]
    public async Task ForeignKeys_AreEnforcedOnTheConnectionsTheAppOpens()
    {
        await MigrateAsync(Target);

        await using (var context = CreateContext())
        {
            await context.Database.OpenConnectionAsync();
            Assert.Equal(1, await context.Database.SqlQueryRaw<int>("SELECT foreign_keys AS Value FROM pragma_foreign_keys").SingleAsync());

            context.Add(TestEntities.RefreshToken(
                id: Guid.NewGuid(),
                userId: "missing-user",
                sessionId: Guid.NewGuid(),
                tokenHash: new string('a', 64),
                createdAt: DateTime.UtcNow,
                lastUsedAt: DateTime.UtcNow,
                expiresAt: DateTime.UtcNow.AddDays(1)));

            var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.Equal(19, Assert.IsType<SqliteException>(error.InnerException).SqliteErrorCode);
        }
    }

    [Fact]
    public async Task DeletingAUser_RemovesTokensAndKeysButHistoryKeepsTheUser()
    {
        await MigrateAsync(Target);
        await SeedAsync(withOrphans: false);
        await MigrateToLatestAsync();

        await using (var context = CreateContext())
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, EmailConfirmed, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled,
                    AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES ('leaving', 'Leaving', 1, 0, 0, 1, 0, 0, 0);
                INSERT INTO RefreshTokens (Id, UserId, TokenHash, CreatedAt, ExpiresAt, LastUsedAt, SessionId)
                VALUES ('10000000-0000-0000-0000-000000000009', 'leaving', 'digest-leaving', '2026-01-01',
                        '2030-01-01', '2026-01-01', '20000000-0000-0000-0000-000000000009');
                INSERT INTO ApiKeys (Id, UserId, Name, Prefix, KeyHash, Scope, CreatedAt)
                VALUES ('30000000-0000-0000-0000-000000000009', 'leaving', 'key', 'ihk_c', 'key-leaving',
                        'ReadOnly', '2026-01-01');
                """);
        }

        await using (var context = CreateContext())
        {
            context.Users.Remove(await context.Users.SingleAsync(user => user.Id == "leaving"));
            await context.SaveChangesAsync();
        }

        Assert.Empty(await QueryAsync("SELECT Id FROM RefreshTokens WHERE UserId = 'leaving'"));
        Assert.Empty(await QueryAsync("SELECT Id FROM ApiKeys WHERE UserId = 'leaving'"));

        await using (var context = CreateContext())
        {
            context.Users.Remove(await context.Users.SingleAsync(user => user.Id == "decider"));
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        await using (var context = CreateContext())
        {
            context.Users.Remove(await context.Users.SingleAsync(user => user.Id == "owner"));
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        Assert.Equal(2, (await QueryAsync("SELECT Id FROM AccessRequests")).Count);
        Assert.Equal(["decider", "owner"], await QueryAsync("SELECT Id FROM AspNetUsers ORDER BY Id"));
    }

    [Fact]
    public async Task AccessRequests_StillLoadWithTheirDecider()
    {
        await MigrateAsync(Target);
        await SeedAsync(withOrphans: false);
        await MigrateToLatestAsync();

        await using var context = CreateContext();
        var requests = await context.AccessRequests.OrderBy(request => request.Id).ToListAsync();

        Assert.Equal(
            [(AccessRequestStatus.Approved, "decider"), (AccessRequestStatus.Denied, (string?)null)],
            requests.Select(request => (request.Status, request.DeciderId)));
        Assert.IsType<ApplicationUser>(await context.Users.SingleAsync(user => user.Id == "decider"));
    }
}
