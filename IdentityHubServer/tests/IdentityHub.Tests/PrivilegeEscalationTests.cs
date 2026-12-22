using System.Net;
using IdentityHub.Api.Configuration;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class PrivilegeEscalationTests : IDisposable
{
    private const string PublicRole = "Customer";
    private const string FuturePublicRole = "Partner";
    private readonly string password = TestSecrets.NewPassword();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public PrivilegeEscalationTests()
    {
        factory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Registration:SelfAssignableRoles:0"] = Roles.User,
            ["Registration:SelfAssignableRoles:1"] = PublicRole,
            ["Registration:SelfAssignableRoles:2"] = FuturePublicRole
        });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<string> LoginAsync(string email, string? secret = null)
    {
        var body = await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, secret ?? password));
        return body.GetProperty("auth").GetProperty("accessToken").GetString()!;
    }

    private Task<string> AdminTokenAsync() => LoginAsync(TestSecrets.AdminEmail, factory.AdminPassword);

    private async Task<(string UserId, string Email, string RoleId, string Token)> CreateLimitedManagerAsync(
        params string[] permissions)
    {
        var email = $"manager-{Guid.NewGuid():N}@example.test";
        string userId;
        string roleId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var role = await identity.CreateRoleAsync($"Mgr{Guid.NewGuid():N}"[..20], null, false, null, CancellationToken.None);
            roleId = role.Value!.Id;
            await identity.SetRolePermissionsAsync(roleId, permissions, CancellationToken.None);
            userId = (await identity.CreateUserAsync("Manager", email, null, password, Roles.User)).Value!.Id;
            await identity.AddToRoleAsync(userId, role.Value.Name);
            await identity.RemoveFromRoleAsync(userId, Roles.User);
        }

        return (userId, email, roleId, await LoginAsync(email));
    }

    private async Task<string> CreateRoleAsync(string name, params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        var role = await identity.CreateRoleAsync(name, null, false, null, CancellationToken.None);
        await identity.SetRolePermissionsAsync(role.Value!.Id, permissions, CancellationToken.None);
        scope.ServiceProvider.GetRequiredService<IPermissionService>().Invalidate();

        return role.Value.Id;
    }

    private async Task<string> CreateMemberAsync(params string[] roles)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
        var userId = (await identity.CreateUserAsync(
            "Member", $"member-{Guid.NewGuid():N}@example.test", null, password, Roles.User)).Value!.Id;

        foreach (var role in roles)
        {
            await identity.AddToRoleAsync(userId, role);
        }

        return userId;
    }

    private async Task<string?> BlockedDetailsAsync(AuditAction action, string actorUserId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.Action == action && log.ActorUserId == actorUserId && !log.Succeeded)
            .Select(log => log.Details)
            .SingleOrDefaultAsync();
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    private async Task<IReadOnlyList<string>> RolePermissionsAsync(string roleId)
    {
        using var scope = factory.Services.CreateScope();
        var role = await scope.ServiceProvider.GetRequiredService<IRoleService>()
            .FindRoleByIdAsync(roleId, CancellationToken.None);
        return role!.Permissions;
    }

    private async Task AssertAuditAsync(AuditAction action, string actorUserId)
    {
        using var scope = factory.Services.CreateScope();
        var found = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .AnyAsync(log => log.Action == action && log.ActorUserId == actorUserId && !log.Succeeded);
        Assert.True(found);
    }

    [Fact]
    public async Task SetPermissions_Escalation_IsForbiddenWithoutChangingTheRole()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        var before = await RolePermissionsAsync(manager.RoleId);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{manager.RoleId}/permissions",
            new { permissions = Permissions.All }, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Equal(before, await RolePermissionsAsync(manager.RoleId));
        await AssertAuditAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId);
    }

    [Fact]
    public async Task SetPermissions_AddingOwnedPermissions_Succeeds()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead, Permissions.UsersRead);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{manager.RoleId}/permissions",
            new { permissions = new[] { Permissions.RolesManage, Permissions.RolesRead, Permissions.UsersRead } },
            manager.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(Permissions.UsersRead, await RolePermissionsAsync(manager.RoleId));
    }

    [Fact]
    public async Task SetPermissions_RemovingPermissions_DoesNotRequireHoldingThem()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead, Permissions.UsersRead);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{manager.RoleId}/permissions",
            new { permissions = new[] { Permissions.RolesManage, Permissions.RolesRead } }, manager.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(Permissions.UsersRead, await RolePermissionsAsync(manager.RoleId));
    }

    [Fact]
    public async Task AssignStrongerRole_ToSelf_IsForbidden()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        string strongRole;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var role = await identity.CreateRoleAsync($"Strong{Guid.NewGuid():N}"[..20], null, false, null, CancellationToken.None);
            strongRole = role.Value!.Name;
            await identity.SetRolePermissionsAsync(role.Value.Id, Permissions.All, CancellationToken.None);
        }

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, $"/api/users/{manager.UserId}/roles", new { role = strongRole }, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        await AssertAuditAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId);
    }

    [Fact]
    public async Task NonAdmin_CannotDeactivateAdmin()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        string adminId;

        using (var scope = factory.Services.CreateScope())
        {
            adminId = (await scope.ServiceProvider.GetRequiredService<IAccountService>()
                .FindByEmailAsync(TestSecrets.AdminEmail))!.Id;
        }

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/users/{adminId}/status", new { isActive = false }, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.AdminAccountRestricted);
        await AssertAuditAsync(AuditAction.AdminAccountProtected, manager.UserId);
    }

    [Fact]
    public async Task Admin_CanDeactivateNonAdmin()
    {
        var admin = await AdminTokenAsync();
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            userId = (await scope.ServiceProvider.GetRequiredService<IAccountService>()
                .CreateUserAsync("Member", $"member-{Guid.NewGuid():N}@example.test", null, password, Roles.User))
                .Value!.Id;
        }

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/users/{userId}/status", new { isActive = false }, admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ApproveAccessRequest_UsesPrivilegePolicy()
    {
        using var test = new AccessRequestTestContext();
        var handler = test.ApproveHandler();
        Assert.Contains(typeof(IPrivilegePolicy), handler.GetType().GetConstructors().Single()
            .GetParameters().Select(parameter => parameter.ParameterType));
    }

    public static TheoryData<string> PublicRoleChanges => ["set_permissions", "rename", "make_requestable", "delete"];

    private Task<HttpResponseMessage> ChangePublicRoleAsync(string change, string roleId, string token) => change switch
    {
        "set_permissions" => ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{roleId}/permissions", new { permissions = new[] { Permissions.RolesRead } },
            token),
        "rename" => ApiTestFactory.SendAsync(client, HttpMethod.Put, $"/api/roles/{roleId}", new { name = "Clients" }, token),
        "make_requestable" => ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{roleId}",
            new { name = PublicRole, isRequestable = true, maxGrantHours = 4 }, token),
        _ => ApiTestFactory.SendAsync(client, HttpMethod.Delete, $"/api/roles/{roleId}", null, token)
    };

    [Theory]
    [MemberData(nameof(PublicRoleChanges))]
    public async Task PublicRole_ChangeByANonAdmin_IsForbiddenAndAudited(string change)
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        var roleId = await CreateRoleAsync(PublicRole);

        using var response = await ChangePublicRoleAsync(change, roleId, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PublicRoleRestricted);
        Assert.Empty(await RolePermissionsAsync(roleId));
        var details = await BlockedDetailsAsync(AuditAction.PublicRoleProtected, manager.UserId);
        Assert.StartsWith($"role {PublicRole}; operation role.", details);
    }

    [Theory]
    [MemberData(nameof(PublicRoleChanges))]
    public async Task PublicRole_ChangeByAnAdmin_Succeeds(string change)
    {
        var admin = await AdminTokenAsync();
        var roleId = await CreateRoleAsync(PublicRole);

        using var response = await ChangePublicRoleAsync(change, roleId, admin);

        Assert.True(response.IsSuccessStatusCode, $"{change} returned {(int)response.StatusCode}");
    }

    [Fact]
    public async Task PublicRole_DefaultUserRole_IsProtected()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        string roleId;

        using (var scope = factory.Services.CreateScope())
        {
            roleId = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Roles
                .SingleAsync(role => role.Name == Roles.User)).Id;
        }

        using var response = await ChangePublicRoleAsync("set_permissions", roleId, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PublicRoleRestricted);
    }

    [Fact]
    public async Task PublicRole_CreatingAConfiguredPublicName_IsForbiddenForNonAdmins()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);

        using var created = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/roles", new { name = FuturePublicRole }, manager.Token);
        var customId = await CreateRoleAsync("Helpdesk");
        using var renamed = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{customId}", new { name = FuturePublicRole }, manager.Token);

        await AssertCodeAsync(created, HttpStatusCode.Forbidden, ErrorCodes.PublicRoleRestricted);
        await AssertCodeAsync(renamed, HttpStatusCode.Forbidden, ErrorCodes.PublicRoleRestricted);
        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Roles
            .AnyAsync(role => role.Name == FuturePublicRole));
    }

    [Fact]
    public async Task PublicRole_RegistrationStillAssignsIt()
    {
        await CreateRoleAsync(PublicRole);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/register",
            new
            {
                fullName = "New Customer",
                email = $"customer-{Guid.NewGuid():N}@example.test",
                password,
                confirmPassword = password,
                role = PublicRole
            });

        Assert.True(response.IsSuccessStatusCode, $"register returned {(int)response.StatusCode}");
    }

    [Fact]
    public async Task SetStatus_OfAStrongerUser_IsForbidden()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        await CreateRoleAsync("Operators", Permissions.UsersManage, Permissions.RolesManage);
        var target = await CreateMemberAsync("Operators");
        var plain = await CreateMemberAsync();

        using var blocked = await ApiTestFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/users/{target}/status", new { isActive = false }, manager.Token);
        using var allowed = await ApiTestFactory.SendAsync(
            client, HttpMethod.Patch, $"/api/users/{plain}/status", new { isActive = false }, manager.Token);

        await AssertCodeAsync(blocked, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(
            "operation user.set_status; missing roles.manage",
            await BlockedDetailsAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId));
        using var scope = factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<IAccountService>().IsActiveAsync(target));
    }

    [Fact]
    public async Task RemoveRole_ThatTheActorDoesNotHold_IsForbidden()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.UsersManage, Permissions.UsersRead);
        await CreateRoleAsync("Auditors", Permissions.AuditRead);
        var target = await CreateMemberAsync("Auditors");

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/users/{target}/roles/Auditors", null, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Equal(
            "operation user.remove_role; missing audit.read",
            await BlockedDetailsAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId));
    }

    [Fact]
    public async Task SetPermissions_RemovingAPermissionTheActorDoesNotHold_IsForbidden()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        var roleId = await CreateRoleAsync("Auditors", Permissions.AuditRead, Permissions.RolesRead);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{roleId}/permissions",
            new { permissions = new[] { Permissions.RolesRead } }, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Contains(Permissions.AuditRead, await RolePermissionsAsync(roleId));
        Assert.Equal(
            "operation role.remove_permissions; missing audit.read",
            await BlockedDetailsAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId));
    }

    [Fact]
    public async Task MakeRequestable_ARoleWithPermissionsTheActorDoesNotHold_IsForbidden()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        var roleId = await CreateRoleAsync("Auditors", Permissions.AuditRead);

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, $"/api/roles/{roleId}",
            new { name = "Auditors", isRequestable = true, maxGrantHours = 4 }, manager.Token);

        await AssertCodeAsync(response, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Equal(
            "operation role.make_requestable; missing audit.read",
            await BlockedDetailsAsync(AuditAction.PrivilegeEscalationBlocked, manager.UserId));
    }

    [Fact]
    public async Task DeleteRole_WithPermissionsTheActorDoesNotHold_IsForbiddenButAllowedForAdmins()
    {
        var manager = await CreateLimitedManagerAsync(Permissions.RolesManage, Permissions.RolesRead);
        var roleId = await CreateRoleAsync("Auditors", Permissions.AuditRead);
        var ownedId = await CreateRoleAsync("Readers", Permissions.RolesRead);

        using var blocked = await ApiTestFactory.SendAsync(client, HttpMethod.Delete, $"/api/roles/{roleId}", null, manager.Token);
        using var owned = await ApiTestFactory.SendAsync(client, HttpMethod.Delete, $"/api/roles/{ownedId}", null, manager.Token);
        using var admin = await ApiTestFactory.SendAsync(
            client, HttpMethod.Delete, $"/api/roles/{roleId}", null, await AdminTokenAsync());

        await AssertCodeAsync(blocked, HttpStatusCode.Forbidden, ErrorCodes.PrivilegeEscalation);
        Assert.Equal(HttpStatusCode.NoContent, owned.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, admin.StatusCode);
    }

    [Fact]
    public async Task StartupWarning_ListsPublicRolesWithPermissionsByNameAndCountOnly()
    {
        await CreateRoleAsync(PublicRole, Permissions.UsersRead, Permissions.AuditRead);

        var found = await StartupWarnings.CollectPublicRolesAsync(factory.Services);

        Assert.Contains((PublicRole, 2), found);
        Assert.DoesNotContain(found, item => item.Role == FuturePublicRole);
    }
}
