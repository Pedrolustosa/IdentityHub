using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;

namespace IdentityHub.Tests;

public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"identityhub-seed-{Guid.NewGuid():N}");
    private readonly string password = TestSecrets.NewPassword();

    public DatabaseInitializerTests() => Directory.CreateDirectory(root);

    private ServiceProvider CreateProvider(
        string? seedPassword = null, Action<IServiceCollection>? configure = null, string environmentName = "Development",
        bool? requireChange = null)
    {
        var settings = TestSecrets.Settings(root, seedPassword ?? password);
        settings["Audit:IntegrityKey"] = TestSecrets.NewJwtKey();

        if (requireChange is not null)
        {
            settings["SeedAdmin:RequirePasswordChange"] = requireChange.ToString();
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var environment = Mock.Of<IHostEnvironment>(
            item => item.EnvironmentName == environmentName && item.ContentRootPath == root);

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(environment)
            .AddInfrastructure(configuration, environment);
        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task FirstRun_CreatesRolesAndAdminAndTheSecondRunChangesNothing()
    {
        await using var provider = CreateProvider();
        await DatabaseInitializer.InitializeAsync(provider);

        string? hash;
        using (var scope = provider.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var admin = await users.FindByEmailAsync(TestSecrets.AdminEmail);

            Assert.True(admin!.MustChangePassword);
            Assert.True(await users.IsInRoleAsync(admin, Roles.Admin));
            Assert.Equal([Roles.Admin, Roles.User], await context.Roles.Select(role => role.Name!).Order().ToListAsync());

            var log = Assert.Single(await context.AuditLogs.ToListAsync());
            Assert.Equal(AuditAction.AdminBootstrapCreated, log.Action);
            Assert.Equal("system", log.ActorEmail);
            hash = admin.PasswordHash;
        }

        await using var second = CreateProvider(TestSecrets.NewPassword());
        await DatabaseInitializer.InitializeAsync(second);

        using (var scope = second.CreateScope())
        {
            var user = Assert.Single(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.ToListAsync());
            Assert.Equal(hash, user.PasswordHash);
        }
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public async Task RequirePasswordChange_CanBeDisabledOnlyInDevelopment(string environment, bool expected)
    {
        await using var provider = CreateProvider(environmentName: environment, requireChange: false);
        await DatabaseInitializer.InitializeAsync(provider);

        using var scope = provider.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.SingleAsync();
        Assert.Equal(expected, user.MustChangePassword);
    }

    [Fact]
    public async Task WeakSeedPassword_ThrowsIdentityCodesWithoutSecrets()
    {
        await using var provider = CreateProvider("weakvalue");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseInitializer.InitializeAsync(provider));

        Assert.Contains("PasswordRequiresDigit", exception.Message);
        Assert.Contains("PasswordRequiresUpper", exception.Message);
        Assert.DoesNotContain("weakvalue", exception.Message);
        Assert.DoesNotContain(TestSecrets.AdminEmail, exception.Message);
    }

    [Fact]
    public async Task RoleStoreFailure_StopsTheSeed()
    {
        var store = new Mock<IRoleStore<ApplicationRole>>();
        store.Setup(item => item.CreateAsync(It.IsAny<ApplicationRole>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "StoreDown", Description = "Store unavailable." }));
        store.Setup(item => item.GetRoleNameAsync(It.IsAny<ApplicationRole>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApplicationRole role, CancellationToken _) => role.Name);

        await using var provider = CreateProvider(configure: services => services.AddScoped(_ => store.Object));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseInitializer.InitializeAsync(provider));

        Assert.Contains("StoreDown: Store unavailable.", exception.Message);
    }

    [Fact]
    public async Task AuditFailure_LeavesNoAdminBehind()
    {
        await using var provider = CreateProvider();

        using (var scope = provider.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;
            await database.MigrateAsync();
            await database.ExecuteSqlRawAsync(AuditTestHost.BlockInserts);
        }

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseInitializer.InitializeAsync(provider));

        Assert.DoesNotContain(password, exception.ToString());
        Assert.DoesNotContain(TestSecrets.AdminEmail, exception.Message);

        using (var scope = provider.CreateScope())
        {
            Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.AnyAsync());
        }
    }

    [Fact]
    public async Task ExistingUserWithoutTheRole_IsPromotedAndKeepsThePassword()
    {
        await using var provider = CreateProvider();
        string? hash;

        using (var scope = provider.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = TestSecrets.AdminEmail, Email = TestSecrets.AdminEmail, FullName = "Root" };
            Assert.True((await users.CreateAsync(user, TestSecrets.NewPassword())).Succeeded);
            hash = user.PasswordHash;
        }

        await DatabaseInitializer.InitializeAsync(provider);

        using (var scope = provider.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByEmailAsync(TestSecrets.AdminEmail);
            Assert.True(await users.IsInRoleAsync(user!, Roles.Admin));
            Assert.Equal(hash, user!.PasswordHash);
        }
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
}
