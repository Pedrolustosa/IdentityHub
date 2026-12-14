using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class AccessSnapshotReaderTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly ServiceProvider provider;
    private readonly IServiceScope scope;
    private readonly AppDbContext context;
    private readonly AccessSnapshotReader reader;

    public AccessSnapshotReaderTests()
    {
        connection.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();

        provider = services.BuildServiceProvider();
        scope = provider.CreateScope();
        context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Database.EnsureCreated();

        AddRole("r-admin", Roles.Admin, true);
        AddRole("r-user", Roles.User, true);
        AddRole("r-support", "Support", false, Permissions.UsersRead);

        AddUser("u-carol", "Carol", "carol@example.test", true, "r-support");
        AddUser("u-ana", "Ana", "ana@example.test", true, "r-admin");
        AddUser("u-bruno", "Bruno", "bruno@example.test", false, "r-support", "r-user");
        AddUser("u-dan", "Dan", "dan@example.test", true, "r-user");
        context.SaveChanges();
        context.ChangeTracker.Clear();

        reader = new AccessSnapshotReader(
            context,
            scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            TimeProvider.System);
    }

    public void Dispose()
    {
        scope.Dispose();
        provider.Dispose();
        connection.Dispose();
    }

    [Fact]
    public async Task LoadRoles_ReturnsPermissionsAndSystemFlags()
    {
        var roles = await reader.LoadRolesAsync(CancellationToken.None);

        Assert.Equal(3, roles.Count);
        Assert.True(roles.Single(role => role.Name == Roles.Admin).IsSystem);
        Assert.Equal([Permissions.UsersRead], roles.Single(role => role.Name == "Support").Permissions);
    }

    [Fact]
    public async Task LoadUsers_ReturnsOnlyRequestedUsersWithRolesAndStatus()
    {
        var users = await reader.LoadUsersAsync(["u-bruno", "missing"], CancellationToken.None);

        var bruno = Assert.Single(users);
        Assert.False(bruno.IsActive);
        Assert.Equal(["Support", Roles.User], bruno.Roles.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ListUsersInRoles_PagesAndOrdersByName()
    {
        var first = await reader.ListUsersInRolesAsync([Roles.Admin, "support"], 1, 2, CancellationToken.None);
        var second = await reader.ListUsersInRolesAsync([Roles.Admin, "support"], 2, 2, CancellationToken.None);

        Assert.Equal(3, first.TotalCount);
        Assert.Equal(2, first.TotalPages);
        Assert.Equal(["Ana", "Bruno"], first.Items.Select(user => user.FullName));
        Assert.Equal(["Carol"], second.Items.Select(user => user.FullName));
    }

    [Fact]
    public async Task GetUserIdsByRole_RespectsTheLimit()
    {
        var ids = await reader.GetUserIdsByRoleAsync("Support", 1, CancellationToken.None);

        Assert.Single(ids);
    }

    [Fact]
    public async Task Reads_NeverTrackOrChangeEntities()
    {
        await reader.LoadRolesAsync(CancellationToken.None);
        await reader.LoadUsersAsync(["u-ana", "u-bruno"], CancellationToken.None);
        await reader.ListUsersInRolesAsync([Roles.Admin], 1, 10, CancellationToken.None);

        Assert.Empty(context.ChangeTracker.Entries());
    }

    private void AddRole(string id, string name, bool isSystem, params string[] permissions)
    {
        context.Roles.Add(new ApplicationRole(name) { Id = id, NormalizedName = name.ToUpperInvariant(), IsSystem = isSystem });

        foreach (var permission in permissions)
        {
            context.RolePermissions.Add(new RolePermission { RoleId = id, Permission = permission });
        }
    }

    private void AddUser(string id, string fullName, string email, bool isActive, params string[] roleIds)
    {
        context.Users.Add(new ApplicationUser
        {
            Id = id,
            FullName = fullName,
            Email = email,
            UserName = email,
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
            LockoutEnd = isActive ? null : DateTimeOffset.MaxValue
        });

        foreach (var roleId in roleIds)
        {
            context.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = roleId });
        }
    }
}
