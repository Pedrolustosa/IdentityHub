using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class UserSearchTests
{
    [Theory]
    [InlineData("Ângela", "angela")]
    [InlineData("JOÃO", "joao")]
    [InlineData("A\u0302ngela", "angela")]
    [InlineData("Ana Souza", "ana souza")]
    public void Normalize_IgnoresCaseAndAccents(string value, string expected)
    {
        Assert.Equal(expected, SearchText.Normalize(value));
    }

    [Fact]
    public async Task Search_FindsAccentedNamesAndSortsThemAlphabetically()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        string[] names = ["Ângela Souza", "bruno Souza", "Zeca Souza", "JOÃO Souza"];

        foreach (var (index, name) in names.Index())
        {
            var created = await identity.CreateUserAsync(
                name, $"person{index}@identityhub.test", null, factory.AdminPassword, Roles.User);
            Assert.True(created.IsSuccess);
        }

        foreach (var term in new[] { "Ângela", "ângela", "angela", "PERSON0@" })
        {
            var page = await SearchAsync(identity, term);
            Assert.Equal(["Ângela Souza"], page);
        }

        Assert.Equal(["JOÃO Souza"], await SearchAsync(identity, "joão"));
        Assert.Equal(
            ["Ângela Souza", "bruno Souza", "JOÃO Souza", "Zeca Souza"], await SearchAsync(identity, "souza"));
    }

    [Fact]
    public async Task Rename_UpdatesTheSearchName()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var created = await identity.CreateUserAsync(
                "Old Name", "person@identityhub.test", null, factory.AdminPassword, Roles.User);
            userId = created.Value!.Id;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            Assert.True((await identity.UpdateProfileAsync(userId, "Érica", null)).IsSuccess);
            Assert.Equal(["Érica"], await SearchAsync(identity, "erica"));
            Assert.Empty(await SearchAsync(identity, "old name"));
        }
    }

    [Fact]
    public async Task CreateUser_WhenTheRoleCannotBeSaved_LeavesNoAccount()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER RejectRoles BEFORE INSERT ON AspNetUserRoles BEGIN SELECT RAISE(ABORT, 'rejected'); END");

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                scope.ServiceProvider.GetRequiredService<IdentityService>().CreateUserAsync(
                    "Person", "person@identityhub.test", null, factory.AdminPassword, Roles.User));
        }

        using var check = factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .AnyAsync(user => user.Email == "person@identityhub.test"));
    }

    [Fact]
    public async Task Migration_FillsTheSearchNameOfExistingUsers()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

        await using (var context = new AppDbContext(options))
        {
            await context.Database.MigrateAsync("20261228024028_AddOpenAccessRequestUniqueIndex");
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO AspNetUsers (
                    Id, FullName, EmailConfirmed, ConcurrencyStamp, PhoneNumberConfirmed,
                    TwoFactorEnabled, LockoutEnabled, AccessFailedCount, MustChangePassword, TokenVersion)
                VALUES ('user-1', 'Ângela', 1, 'concurrency-1', 0, 0, 1, 0, 0, 3)
                """);
            await context.Database.MigrateAsync("20261230024532_AddUserSearchName");
            await SearchNameBackfill.RunAsync(
                context, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, CancellationToken.None);
        }

        await using (var context = new AppDbContext(options))
        {
            var user = await context.Users.SingleAsync();
            Assert.Equal("angela", user.SearchName);
            Assert.Equal("concurrency-1", user.ConcurrencyStamp);
            Assert.Equal(3, user.TokenVersion);
        }
    }

    private static async Task<List<string>> SearchAsync(IdentityService identity, string term)
    {
        var page = await identity.ListUsersAsync(term, null, null, 1, 10, CancellationToken.None);
        return page.Items.Select(user => user.FullName).ToList();
    }
}
