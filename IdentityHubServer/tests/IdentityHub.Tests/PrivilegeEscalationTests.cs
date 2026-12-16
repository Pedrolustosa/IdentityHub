using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class PrivilegeEscalationTests : IDisposable
{
    private readonly string password = TestSecrets.NewPassword();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public PrivilegeEscalationTests()
    {
        factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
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
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            var role = await identity.CreateRoleAsync($"Mgr{Guid.NewGuid():N}"[..20], null, false, null, CancellationToken.None);
            roleId = role.Value!.Id;
            await identity.SetRolePermissionsAsync(roleId, permissions, CancellationToken.None);
            userId = (await identity.CreateUserAsync("Manager", email, null, password, Roles.User)).Value!.Id;
            await identity.AddToRoleAsync(userId, role.Value.Name);
            await identity.RemoveFromRoleAsync(userId, Roles.User);
        }

        return (userId, email, roleId, await LoginAsync(email));
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    private async Task<IReadOnlyList<string>> RolePermissionsAsync(string roleId)
    {
        using var scope = factory.Services.CreateScope();
        var role = await scope.ServiceProvider.GetRequiredService<IIdentityService>()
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
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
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
            adminId = (await scope.ServiceProvider.GetRequiredService<IIdentityService>()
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
            userId = (await scope.ServiceProvider.GetRequiredService<IIdentityService>()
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
}
