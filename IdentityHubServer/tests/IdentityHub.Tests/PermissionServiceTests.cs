using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace IdentityHub.Tests;

public sealed class PermissionServiceTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;
    private readonly MemoryCache cache = new(new MemoryCacheOptions());
    private readonly PermissionService service;

    public PermissionServiceTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        service = new PermissionService(context, cache, TimeProvider.System);

        AddRole("role-admin", Roles.Admin, true);
        AddRole("role-user", Roles.User, true);
        AddRole("role-support", "Support", false, Permissions.UsersRead, Permissions.AuditRead, "legacy.removed");
        AddRole("role-analyst", "Analyst", false, Permissions.DashboardRead, Permissions.AuditRead);
        context.SaveChanges();
    }

    public void Dispose()
    {
        context.Dispose();
        cache.Dispose();
        connection.Dispose();
    }

    private void AddRole(string id, string name, bool isSystem, params string[] permissions)
    {
        context.Roles.Add(new ApplicationRole(name) { Id = id, NormalizedName = name.ToUpperInvariant(), IsSystem = isSystem });
        context.RolePermissions.AddRange(permissions.Select(permission => new RolePermission { RoleId = id, Permission = permission }));
    }

    [Fact]
    public async Task Admin_HasEveryPermission_WithoutRolePermissionRows()
    {
        Assert.Empty(context.RolePermissions.Where(item => item.RoleId == "role-admin"));

        Assert.Equal(Permissions.All, await service.GetPermissionsAsync(["admin"]));
        Assert.True(await service.HasPermissionAsync([Roles.Admin], Permissions.RolesManage));
    }

    [Fact]
    public async Task CustomRole_HasOnlyGrantedKnownPermissions()
    {
        var permissions = await service.GetPermissionsAsync(["Support"]);

        Assert.Equal([Permissions.UsersRead, Permissions.AuditRead], permissions);
        Assert.False(await service.HasPermissionAsync(["Support"], Permissions.UsersManage));
    }

    [Fact]
    public async Task User_HasNoPermissionsByDefault()
    {
        Assert.Empty(await service.GetPermissionsAsync([Roles.User]));
        Assert.Empty(await service.GetPermissionsAsync([]));
    }

    [Fact]
    public async Task MultipleRoles_CombineTheirPermissions()
    {
        var permissions = await service.GetPermissionsAsync(["Support", "analyst", Roles.User]);

        Assert.Equal([Permissions.UsersRead, Permissions.AuditRead, Permissions.DashboardRead], permissions);
    }

    [Fact]
    public async Task ChangingPermissions_IsSeenOnlyAfterInvalidate()
    {
        Assert.False(await service.HasPermissionAsync(["Support"], Permissions.UsersManage));

        context.RolePermissions.Add(new RolePermission { RoleId = "role-support", Permission = Permissions.UsersManage });
        await context.SaveChangesAsync();

        Assert.False(await service.HasPermissionAsync(["Support"], Permissions.UsersManage));

        service.Invalidate();

        Assert.True(await service.HasPermissionAsync(["Support"], Permissions.UsersManage));
    }

    [Fact]
    public async Task Invalidate_IsSharedAcrossServiceInstances()
    {
        Assert.Empty(await service.GetPermissionsAsync([Roles.User]));

        context.RolePermissions.Add(new RolePermission { RoleId = "role-user", Permission = Permissions.DashboardRead });
        await context.SaveChangesAsync();

        new PermissionService(context, cache, TimeProvider.System).Invalidate();

        Assert.Equal([Permissions.DashboardRead], await service.GetPermissionsAsync([Roles.User]));
    }
}
