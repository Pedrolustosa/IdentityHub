using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class PrivilegePolicyTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly Mock<IPermissionService> permissions = new();
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private PrivilegePolicy Create() => new(permissions.Object, identity.Object, audit.Object, telemetry.Metrics);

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
        identity.Setup(service => service.FindByIdAsync("user-1"))
            .ReturnsAsync(new UserDto("user-1", "Member", "m@test", null, [Roles.User]));

        Assert.True(await Create().CanModifyUserAsync("actor", ["User"], "user-1"));
    }

    [Fact]
    public async Task CanModifyUser_AdminTargetByNonAdmin_Denies()
    {
        identity.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Admin", "a@test", null, [Roles.Admin]));

        Assert.False(await Create().CanModifyUserAsync("actor", ["User"], "admin-2"));
    }

    [Fact]
    public async Task CanModifyUser_AdminTargetByAdmin_Allows()
    {
        identity.Setup(service => service.FindByIdAsync("admin-2"))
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
        identity.Setup(service => service.FindByIdAsync("admin-2"))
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

    public void Dispose() => telemetry.Dispose();
}
