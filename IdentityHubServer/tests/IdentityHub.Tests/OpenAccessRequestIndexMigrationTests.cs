using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class OpenAccessRequestIndexMigrationTests : IDisposable
{
    private const string Previous = "20261228013952_AddTwoFactorLastStep";
    private const string Target = "20261228024028_AddOpenAccessRequestUniqueIndex";
    private const string IndexName = "IX_AccessRequests_RequesterId_RoleId";

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly DateTime now = DateTime.UtcNow;
    private int created;

    public OpenAccessRequestIndexMigrationTests() => connection.Open();

    public void Dispose() => connection.Dispose();

    private async Task MigrateAsync(string target)
    {
        await using var context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await context.Database.MigrateAsync(target);
    }

    private async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();

        while (await reader.ReadAsync())
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue)));
        }

        return rows;
    }

    private async Task<Dictionary<string, List<string>>> OtherTablesAsync()
    {
        var tables = await QueryAsync(
            """
            SELECT name FROM sqlite_master
            WHERE type = 'table' AND name NOT IN ('AccessRequests', '__EFMigrationsHistory', '__EFMigrationsLock')
            """);
        var content = new Dictionary<string, List<string>>();

        foreach (var table in tables)
        {
            content[table] = await QueryAsync($"SELECT * FROM \"{table}\"");
        }

        return content;
    }

    private Task AddUserAsync(string id) => ExecuteAsync(
        """
        INSERT INTO AspNetUsers (
            Id, FullName, UserName, NormalizedUserName, EmailConfirmed, PhoneNumberConfirmed,
            TwoFactorEnabled, LockoutEnabled, AccessFailedCount, MustChangePassword, TokenVersion)
        VALUES ($id, $id, $id, $id, 1, 0, 0, 1, 0, 0, 5)
        """,
        ("$id", id));

    private Task AddAsync(string label, string requester, string role, string status, double? grantHoursLeft = null)
    {
        var createdAt = now.AddMinutes(-600 + created++);

        return ExecuteAsync(
            """
            INSERT INTO AccessRequests (
                Id, RequesterId, RequesterEmail, RoleId, RoleName, RequestedHours, Reason, Status, CreatedAt,
                GrantStartsAt, GrantExpiresAt)
            VALUES ($id, $requester, 'masked', $role, $role, 2, $label, $status, $created, $starts, $expires)
            """,
            ("$id", Guid.NewGuid().ToString().ToUpperInvariant()),
            ("$requester", requester),
            ("$role", role),
            ("$label", label),
            ("$status", status),
            ("$created", createdAt),
            ("$starts", grantHoursLeft is null ? null : createdAt),
            ("$expires", grantHoursLeft is null ? null : now.AddHours(grantHoursLeft.Value)));
    }

    private async Task<Dictionary<string, string>> StatusesAsync() =>
        (await QueryAsync("SELECT Reason, Status FROM AccessRequests"))
        .Select(row => row.Split('|'))
        .ToDictionary(row => row[0], row => row[1]);

    private async Task<Dictionary<string, string>> VersionsAsync() =>
        (await QueryAsync("SELECT Id, TokenVersion FROM AspNetUsers"))
        .Select(row => row.Split('|'))
        .ToDictionary(row => row[0], row => row[1]);

    private Task<List<string>> IndexAsync() =>
        QueryAsync($"SELECT name FROM sqlite_master WHERE type = 'index' AND name = '{IndexName}'");

    [Fact]
    public async Task EmptyDatabase_UpDownUp_OnlyTouchesTheIndex()
    {
        await MigrateAsync(Previous);
        Assert.Empty(await IndexAsync());

        await MigrateAsync(Target);
        Assert.Single(await IndexAsync());

        await MigrateAsync(Previous);
        Assert.Empty(await IndexAsync());

        await MigrateAsync(Target);
        Assert.Single(await IndexAsync());
    }

    [Fact]
    public async Task WithoutDuplicates_NothingChanges()
    {
        await MigrateAsync(Previous);
        await AddUserAsync("one");
        await AddUserAsync("two");
        await AddAsync("pending", "one", "support", "Pending");
        await AddAsync("other role", "one", "billing", "Approved", 1);
        await AddAsync("other user", "two", "support", "Pending");
        await AddAsync("overdue alone", "two", "billing", "Approved", -1);
        await AddAsync("closed 1", "two", "audit", "Denied");
        await AddAsync("closed 2", "two", "audit", "Revoked", -1);
        var requests = await QueryAsync("SELECT * FROM AccessRequests");
        var others = await OtherTablesAsync();

        await MigrateAsync(Target);

        Assert.Equal(requests, await QueryAsync("SELECT * FROM AccessRequests"));
        Assert.Equal(others, await OtherTablesAsync());
    }

    [Fact]
    public async Task Duplicates_KeepTheOldestAndEndTheOthers()
    {
        await MigrateAsync(Previous);

        foreach (var user in new[] { "pending", "approved", "mixed", "reversed", "overdue", "ended", "calm" })
        {
            await AddUserAsync(user);
        }

        await AddAsync("pending 1", "pending", "support", "Pending");
        await AddAsync("pending 2", "pending", "support", "Pending");
        await AddAsync("pending 3", "pending", "support", "Pending");
        await AddAsync("pending closed", "pending", "support", "Denied");
        await AddAsync("approved 1", "approved", "support", "Approved", 1);
        await AddAsync("approved 2", "approved", "support", "Approved", 1);
        await AddAsync("approved 3", "approved", "support", "Approved", 1);
        await AddAsync("mixed 1", "mixed", "support", "Approved", 1);
        await AddAsync("mixed 2", "mixed", "support", "Pending");
        await AddAsync("reversed 1", "reversed", "support", "Pending");
        await AddAsync("reversed 2", "reversed", "support", "Approved", 1);
        await AddAsync("overdue 1", "overdue", "support", "Approved", -1);
        await AddAsync("overdue 2", "overdue", "support", "Approved", 1);
        await AddAsync("ended 1", "ended", "support", "Approved", -2);
        await AddAsync("ended 2", "ended", "support", "Approved", -1);
        await AddAsync("calm", "calm", "support", "Pending");
        var untouched = await QueryAsync(
            "SELECT * FROM AccessRequests WHERE Reason IN ('pending 1', 'pending closed', 'approved 1', 'mixed 1', 'reversed 1', 'overdue 2', 'ended 1', 'calm')");
        var others = await OtherTablesAsync();
        others.Remove("AspNetUsers");

        await MigrateAsync(Target);

        var statuses = await StatusesAsync();
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["pending 1"] = "Pending",
                ["pending 2"] = "Cancelled",
                ["pending 3"] = "Cancelled",
                ["pending closed"] = "Denied",
                ["approved 1"] = "Approved",
                ["approved 2"] = "Revoked",
                ["approved 3"] = "Revoked",
                ["mixed 1"] = "Approved",
                ["mixed 2"] = "Cancelled",
                ["reversed 1"] = "Pending",
                ["reversed 2"] = "Revoked",
                ["overdue 1"] = "Expired",
                ["overdue 2"] = "Approved",
                ["ended 1"] = "Approved",
                ["ended 2"] = "Expired",
                ["calm"] = "Pending"
            },
            statuses);
        Assert.Equal(
            untouched,
            await QueryAsync(
                "SELECT * FROM AccessRequests WHERE Reason IN ('pending 1', 'pending closed', 'approved 1', 'mixed 1', 'reversed 1', 'overdue 2', 'ended 1', 'calm')"));
        Assert.Empty(await QueryAsync(
            "SELECT Reason FROM AccessRequests WHERE Status IN ('Cancelled', 'Revoked', 'Expired') AND EndedAt IS NULL"));
        Assert.Empty(await QueryAsync("SELECT Reason FROM AccessRequests WHERE Status = 'Expired' AND EndedAt <> GrantExpiresAt"));

        await using (var context = new AppDbContext(
                         new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options))
        {
            var revoked = await context.AccessRequests.AsNoTracking().FirstAsync(item => item.Reason == "approved 2");
            Assert.InRange(revoked.EndedAt!.Value, now.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        }

        Assert.Equal(
            new Dictionary<string, string>
            {
                ["pending"] = "5",
                ["approved"] = "6",
                ["mixed"] = "5",
                ["reversed"] = "6",
                ["overdue"] = "6",
                ["ended"] = "6",
                ["calm"] = "5"
            },
            await VersionsAsync());
        var after = await OtherTablesAsync();
        after.Remove("AspNetUsers");
        Assert.Equal(others, after);
        Assert.Empty(await QueryAsync("PRAGMA foreign_key_check"));

        var migrated = await QueryAsync("SELECT * FROM AccessRequests");
        await MigrateAsync(Previous);
        Assert.Empty(await IndexAsync());
        Assert.Equal(migrated, await QueryAsync("SELECT * FROM AccessRequests"));

        await MigrateAsync(Target);
        Assert.Single(await IndexAsync());
        Assert.Equal(migrated, await QueryAsync("SELECT * FROM AccessRequests"));
    }
}
