using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class TwoFactorLastStepMigrationTests : IDisposable
{
    private const string Previous = "20261222033213_AddPaginationIndexes";
    private const string Target = "20261228013952_AddTwoFactorLastStep";

    private readonly SqliteConnection connection = new("Data Source=:memory:");

    public TwoFactorLastStepMigrationTests() => connection.Open();

    public void Dispose() => connection.Dispose();

    private async Task MigrateAsync(string target)
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync(target);
    }

    private AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    private async Task<Dictionary<string, object>> UserAsync()
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM AspNetUsers";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());

        return Enumerable.Range(0, reader.FieldCount).ToDictionary(reader.GetName, reader.GetValue);
    }

    [Fact]
    public async Task UpDownUp_KeepsTheUserAndStartsWithoutALastStep()
    {
        await MigrateAsync(Previous);
        await using (var insert = connection.CreateCommand())
        {
            insert.CommandText =
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                    PasswordHash, SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed,
                    TwoFactorEnabled, LockoutEnabled, AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES
                    ('user-1', 'One', 'one@test', 'ONE@TEST', 'one@test', 'ONE@TEST', 1,
                     'hash-1', 'stamp-1', 'concurrency-1', 0, 1, 1, 0, 0, 3)
                """;
            await insert.ExecuteNonQueryAsync();
        }

        var original = await UserAsync();

        await MigrateAsync(Target);
        var migrated = await UserAsync();
        Assert.Equal(DBNull.Value, migrated["TwoFactorLastStep"]);
        migrated.Remove("TwoFactorLastStep");
        Assert.Equal(original, migrated);

        await using (var context = CreateContext())
        {
            await context.Users.ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.TwoFactorLastStep, 60_000_000));
        }

        await MigrateAsync(Previous);
        Assert.Equal(original, await UserAsync());

        await MigrateAsync(Target);
        Assert.Equal(DBNull.Value, (await UserAsync())["TwoFactorLastStep"]);
    }
}
