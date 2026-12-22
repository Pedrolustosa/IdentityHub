using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class PrivilegePolicyTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly Mock<IPermissionService> permissions = new();
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IRegistrationPolicy> registration = new();

    private PrivilegePolicy Create() =>
        new(permissions.Object, accountService.Object, registration.Object, audit.Object, telemetry.Metrics);

    [Fact]
    public async Task CanGrant_WithAllOwnedPermissions_Allows()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead, Permissions.UsersManage]);

        Assert.True(await Create().CanGrantAsync(
            "actor", ["Manager"], [Permissions.UsersRead, Permissions.UsersManage], PrivilegePossession.PermanentRoles));
    }

    [Fact]
    public async Task CanGrant_MissingOnePermission_Denies()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead]);

        Assert.False(await Create().CanGrantAsync(
            "actor", ["Manager"], [Permissions.UsersRead, Permissions.UsersManage], PrivilegePossession.PermanentRoles));
    }

    [Fact]
    public async Task CanGrant_EmptySet_Allows()
    {
        Assert.True(await Create().CanGrantAsync("actor", ["User"], [], PrivilegePossession.PermanentRoles));
        permissions.Verify(
            service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CanGrant_AdminActor_IsExemptForPermanentGrants()
    {
        Assert.True(await Create().CanGrantAsync(
            "admin", [Roles.Admin], Permissions.All, PrivilegePossession.PermanentRoles));
        permissions.Verify(
            service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CanGrant_ComparesPermissionNamesOrdinarily()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead]);

        Assert.False(await Create().CanGrantAsync(
            "actor", ["Manager"], ["Users.Read"], PrivilegePossession.PermanentRoles));
    }

    [Fact]
    public async Task CanGrant_Permanent_IgnoresTemporaryPermissions()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.RolesRead]);
        permissions.Setup(service => service.GetUserPermissionsAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PermissionsResponse(false, [Permissions.RolesRead, Permissions.RolesManage], []));

        Assert.False(await Create().CanGrantAsync(
            "actor", ["User"], [Permissions.RolesManage], PrivilegePossession.PermanentRoles));
    }

    [Fact]
    public async Task CanGrant_Effective_UsesTemporaryPermissions()
    {
        permissions.Setup(service => service.GetUserPermissionsAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PermissionsResponse(false, [Permissions.RolesManage], []));

        Assert.True(await Create().CanGrantAsync(
            "actor", ["User"], [Permissions.RolesManage], PrivilegePossession.Effective));
    }

    [Fact]
    public async Task CanModifyUser_NonAdminTarget_Allows()
    {
        accountService.Setup(service => service.FindByIdAsync("user-1"))
            .ReturnsAsync(new UserDto("user-1", "Member", "m@test", null, [Roles.User]));

        Assert.True(await Create().CanModifyUserAsync("actor", ["User"], "user-1"));
    }

    [Fact]
    public async Task CanModifyUser_AdminTargetByNonAdmin_Denies()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Admin", "a@test", null, [Roles.Admin]));

        Assert.False(await Create().CanModifyUserAsync("actor", ["User"], "admin-2"));
    }

    [Fact]
    public async Task CanModifyUser_AdminTargetByAdmin_Allows()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Admin", "a@test", null, [Roles.Admin]));

        Assert.True(await Create().CanModifyUserAsync("actor", [Roles.Admin], "admin-2"));
    }

    [Fact]
    public async Task EnsureCanGrantPermanently_WhenDenied_RecordsOneBlockedEscalation()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead]);

        var result = await Create().EnsureCanGrantPermanentlyAsync(
            "actor", ["Manager"], [Permissions.UsersManage], "target", null, null, null);

        Assert.Equal(ErrorCodes.PrivilegeEscalation, result.Code);
        Assert.Equal(
            "grant_permissions",
            telemetry.Single(MetricNames.PrivilegeEscalationBlocked).Tag(MetricNames.OperationTag));
    }

    [Fact]
    public async Task EnsureCanModifyUser_AdminTargetByNonAdmin_RecordsOneBlockedEscalation()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Admin", "a@test", null, [Roles.Admin]));

        var result = await Create().EnsureCanModifyUserAsync("actor", ["User"], "admin-2", null, null, null);

        Assert.Equal(ErrorCodes.AdminAccountRestricted, result.Code);
        Assert.Equal(
            "modify_admin_account",
            telemetry.Single(MetricNames.PrivilegeEscalationBlocked).Tag(MetricNames.OperationTag));
    }

    [Fact]
    public async Task AllowedOperations_RecordNoBlockedEscalation()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead]);

        Assert.True((await Create().EnsureCanGrantPermanentlyAsync(
            "actor", ["Manager"], [Permissions.UsersRead], "target", null, null, null)).IsSuccess);
        Assert.True((await Create().EnsureCanModifyUserAsync("actor", ["User"], "user-2", null, null, null)).IsSuccess);
        Assert.False(await Create().CanGrantAsync(
            "actor", ["Manager"], [Permissions.UsersManage], PrivilegePossession.PermanentRoles));

        Assert.Empty(telemetry.Of(MetricNames.PrivilegeEscalationBlocked));
    }

    private static PrivilegeActor Actor(params string[] roles) => new("actor", roles, null, null);

    [Fact]
    public async Task EnsureOwns_MissingPermanentPermission_IsForbiddenWithTheOperation()
    {
        permissions.Setup(service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersRead]);

        var result = await Create().EnsureOwnsAsync(
            Actor("Manager"), [Permissions.UsersRead, Permissions.AuditRead], PrivilegeOperation.DeleteRole, null);

        Assert.Equal(ErrorKind.Forbidden, result.Kind);
        Assert.Equal(ErrorCodes.PrivilegeEscalation, result.Code);
        Assert.Equal("delete_role", telemetry.Single(MetricNames.PrivilegeEscalationBlocked).Tag(MetricNames.OperationTag));
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Details == "operation role.delete; missing audit.read" && !entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task EnsureOwns_AdminOrEmptySet_IsAllowedWithoutLookingUpPermissions()
    {
        Assert.True((await Create().EnsureOwnsAsync(
            Actor(Roles.Admin), [Permissions.AuditRead], PrivilegeOperation.DeleteRole, null)).IsSuccess);
        Assert.True((await Create().EnsureOwnsAsync(Actor("Manager"), [], PrivilegeOperation.DeleteRole, null)).IsSuccess);

        permissions.Verify(
            service => service.GetPermissionsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EnsureCanManageUser_ComparesThePermanentPermissionsOfTheTarget()
    {
        accountService.Setup(service => service.FindByIdAsync("user-2"))
            .ReturnsAsync(new UserDto("user-2", "Member", "m@test", null, ["Operators"]));
        permissions.Setup(service => service.GetPermissionsAsync(
                It.Is<IEnumerable<string>>(roles => roles.Contains("Operators")), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.RolesManage]);
        permissions.Setup(service => service.GetPermissionsAsync(
                It.Is<IEnumerable<string>>(roles => roles.Contains("Manager")), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Permissions.UsersManage]);

        var result = await Create().EnsureCanManageUserAsync(Actor("Manager"), "user-2", PrivilegeOperation.SetUserStatus);
        var missing = await Create().EnsureCanManageUserAsync(Actor("Manager"), "missing", PrivilegeOperation.SetUserStatus);

        Assert.Equal(ErrorCodes.PrivilegeEscalation, result.Code);
        Assert.True(missing.IsSuccess);
    }

    [Theory]
    [InlineData("customer", true)]
    [InlineData("Customer", true)]
    [InlineData("Support", false)]
    [InlineData(null, false)]
    public void IsPublicRole_UsesTheRegistrationRoles(string? name, bool expected)
    {
        registration.Setup(policy => policy.SelfAssignableRoles).Returns(["Customer"]);

        Assert.Equal(expected, Create().IsPublicRole(name));
    }

    [Fact]
    public async Task EnsureCanChangeRole_PublicRoleByNonAdmin_IsRestrictedAndAudited()
    {
        registration.Setup(policy => policy.SelfAssignableRoles).Returns(["Customer"]);

        var blocked = await Create().EnsureCanChangeRoleAsync(Actor("Manager"), ["Support", "customer"], RoleOperations.Rename);
        var admin = await Create().EnsureCanChangeRoleAsync(Actor(Roles.Admin), ["Customer"], RoleOperations.Rename);
        var other = await Create().EnsureCanChangeRoleAsync(Actor("Manager"), ["Support"], RoleOperations.Rename);

        Assert.Equal(ErrorKind.Forbidden, blocked.Kind);
        Assert.Equal(ErrorCodes.PublicRoleRestricted, blocked.Code);
        Assert.True(admin.IsSuccess);
        Assert.True(other.IsSuccess);
        Assert.Equal(
            "change_public_role", telemetry.Single(MetricNames.PrivilegeEscalationBlocked).Tag(MetricNames.OperationTag));
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == Domain.Enums.AuditAction.PublicRoleProtected
                    && entry.Details == "role Customer; operation role.rename"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    public void Dispose() => telemetry.Dispose();
}
