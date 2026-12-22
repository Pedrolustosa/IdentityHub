using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Application.Features.Role.Handler;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class RoleCommandHandlerTests
{
    private readonly Mock<IRoleService> roleService = new();
    private readonly Mock<IPermissionService> permissions = new();
    private readonly Mock<IPrivilegePolicy> privilege = new();
    private readonly Mock<IAuditService> audit = new();

    public RoleCommandHandlerTests()
    {
        privilege.Setup(policy => policy.EnsureCanGrantPermanentlyAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        privilege.Setup(policy => policy.EnsureCanChangeRoleAsync(
                It.IsAny<PrivilegeActor>(), It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        privilege.Setup(policy => policy.EnsureOwnsAsync(
                It.IsAny<PrivilegeActor>(), It.IsAny<IEnumerable<string>>(), It.IsAny<PrivilegeOperation>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
    }

    private static RoleDto Role(string id, string name, bool isSystem = false, int userCount = 0, params string[] granted) =>
        new(id, name, null, isSystem, userCount, granted);

    private void SetupRole(RoleDto role) =>
        roleService.Setup(service => service.FindRoleByIdAsync(role.Id, It.IsAny<CancellationToken>())).ReturnsAsync(role);

    [Fact]
    public async Task Create_WithExistingNameIgnoringCase_ReturnsRoleNameInUse()
    {
        roleService.Setup(service => service.RoleNameExistsAsync("SUPPORT", null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await new CreateRoleCommandHandler(roleService.Object, privilege.Object, new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new CreateRoleCommand(" SUPPORT ", null, "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.RoleNameInUse, result.Code);
        roleService.Verify(
            service => service.CreateRoleAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Create_WithNewName_CreatesRoleAndRecordsAudit()
    {
        roleService.Setup(service => service.CreateRoleAsync("Support", "Help desk", false, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RoleDto>.Success(Role("role-1", "Support")));

        var result = await new CreateRoleCommandHandler(roleService.Object, privilege.Object, new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new CreateRoleCommand("Support", " Help desk ", "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.RoleCreated && entry.Details == "Support" && entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("bad!name")]
    [InlineData(" Support")]
    [InlineData("Support  Team")]
    [InlineData("")]
    public void CreateRequest_WithInvalidName_IsRejected(string name)
    {
        Assert.False(RequestValidation.IsValid(new CreateRoleRequest(name)));
    }

    [Theory]
    [InlineData("Support")]
    [InlineData("Help-Desk_2")]
    [InlineData("Suporte Técnico")]
    public void CreateRequest_WithValidName_IsAccepted(string name)
    {
        Assert.True(RequestValidation.IsValid(new CreateRoleRequest(name, "Optional description")));
    }

    [Fact]
    public void SetPermissionsRequest_WithDuplicates_IsRejected()
    {
        var duplicated = new SetRolePermissionsRequest([Permissions.UsersRead, Permissions.UsersRead]);
        var distinct = new SetRolePermissionsRequest([Permissions.UsersRead, Permissions.AuditRead]);

        Assert.NotEmpty(duplicated.Validate(new ValidationContext(duplicated)));
        Assert.Empty(distinct.Validate(new ValidationContext(distinct)));
    }

    [Fact]
    public async Task Update_SystemRole_ReturnsSystemRoleProtected()
    {
        SetupRole(Role("role-user", Roles.User, isSystem: true));

        var result = await new UpdateRoleCommandHandler(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new UpdateRoleCommand("role-user", "Members", null, "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.SystemRoleProtected, result.Code);
    }

    [Fact]
    public async Task Update_AdminRequestable_WhenNotAllowed_IsRejected()
    {
        SetupRole(Role("role-admin", Roles.Admin, isSystem: true) with { CanBeRequestable = false });

        var result = await new UpdateRoleCommandHandler(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new UpdateRoleCommand("role-admin", Roles.Admin, null, "admin-1", [Roles.Admin], null, null, true, 2), CancellationToken.None);

        Assert.Equal(ErrorCodes.SystemRoleProtected, result.Code);
        roleService.Verify(
            service => service.UpdateRoleAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_AdminRequestable_WhenAllowed_ChangesOnlyRequestability()
    {
        SetupRole(Role("role-admin", Roles.Admin, isSystem: true) with { CanBeRequestable = true });
        roleService.Setup(service => service.UpdateRoleAsync("role-admin", Roles.Admin, null, true, 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RoleDto>.Success(Role("role-admin", Roles.Admin, isSystem: true) with { IsRequestable = true, MaxGrantHours = 2 }));

        var renamed = await new UpdateRoleCommandHandler(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new UpdateRoleCommand("role-admin", "Root", null, "admin-1", [Roles.Admin], null, null, true, 2), CancellationToken.None);
        var flagged = await new UpdateRoleCommandHandler(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new UpdateRoleCommand("role-admin", Roles.Admin, null, "admin-1", [Roles.Admin], null, null, true, 2), CancellationToken.None);

        Assert.Equal(ErrorCodes.SystemRoleProtected, renamed.Code);
        Assert.True(flagged.IsSuccess);
        permissions.Verify(service => service.Invalidate(), Times.Once);
    }

    [Fact]
    public async Task Update_RequestableWithoutMaxHours_IsRejected()
    {
        SetupRole(Role("role-1", "Support") with { CanBeRequestable = true });

        var result = await new UpdateRoleCommandHandler(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object))
            .HandleAsync(new UpdateRoleCommand("role-1", "Support", null, "admin-1", [Roles.Admin], null, null, true, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
    }

    private SetRolePermissionsCommandHandler SetPermissionsHandler() =>
        new(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task SetPermissions_WithUnknownPermission_ReturnsUnknownPermission()
    {
        SetupRole(Role("role-1", "Support"));

        var result = await SetPermissionsHandler().HandleAsync(
            new SetRolePermissionsCommand("role-1", [Permissions.UsersRead, "users.delete"], "admin-1", [Roles.Admin], null, null),
            CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.UnknownPermission, result.Code);
        roleService.Verify(
            service => service.SetRolePermissionsAsync(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SetPermissions_OnAdminRole_ReturnsAdminRoleLocked()
    {
        SetupRole(Role("role-admin", Roles.Admin, isSystem: true));

        var result = await SetPermissionsHandler().HandleAsync(
            new SetRolePermissionsCommand("role-admin", [Permissions.UsersRead], "admin-1", [Roles.Admin], null, null),
            CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.AdminRoleLocked, result.Code);
    }

    [Fact]
    public async Task SetPermissions_RemovingOwnLastRolesManage_ReturnsWouldLockOut()
    {
        SetupRole(Role("role-1", "Managers", false, 2, Permissions.RolesRead, Permissions.RolesManage));
        permissions.Setup(service => service.HasPermissionAsync(
                It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { Roles.User })),
                Permissions.RolesManage,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await SetPermissionsHandler().HandleAsync(
            new SetRolePermissionsCommand("role-1", [Permissions.RolesRead], "manager-1", ["managers", Roles.User], null, null),
            CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.WouldLockOut, result.Code);
        permissions.Verify(service => service.Invalidate(), Times.Never);
    }

    [Fact]
    public async Task SetPermissions_WhenAnotherOwnRoleStillGrantsRolesManage_Succeeds()
    {
        SetupRole(Role("role-1", "Managers", false, 2, Permissions.RolesManage));
        permissions.Setup(service => service.HasPermissionAsync(
                It.IsAny<IEnumerable<string>>(), Permissions.RolesManage, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var result = await SetPermissionsHandler().HandleAsync(
            new SetRolePermissionsCommand("role-1", [], "manager-1", ["Managers", "Owners"], null, null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task SetPermissions_SavesInCatalogOrder_InvalidatesCache_AndAuditsCountsOnly()
    {
        SetupRole(Role("role-1", "Support", false, 0, Permissions.UsersManage));

        var result = await SetPermissionsHandler().HandleAsync(
            new SetRolePermissionsCommand("role-1", [Permissions.AuditRead, Permissions.UsersRead], "admin-1", [Roles.Admin], null, null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal([Permissions.UsersRead, Permissions.AuditRead], result.Value!.Permissions);
        roleService.Verify(
            service => service.SetRolePermissionsAsync(
                "role-1",
                It.Is<IReadOnlyCollection<string>>(items => items.SequenceEqual(new[] { Permissions.UsersRead, Permissions.AuditRead })),
                It.IsAny<CancellationToken>()),
            Times.Once);
        permissions.Verify(service => service.Invalidate(), Times.Once);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RolePermissionsChanged && entry.Details == "Support: +2 -1" && entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private DeleteRoleCommandHandler DeleteHandler() => new(roleService.Object, permissions.Object, privilege.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task Delete_SystemRole_ReturnsSystemRoleProtected()
    {
        SetupRole(Role("role-user", Roles.User, isSystem: true));

        var result = await DeleteHandler().HandleAsync(new DeleteRoleCommand("role-user", "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.SystemRoleProtected, result.Code);
    }

    [Fact]
    public async Task Delete_RoleWithUsers_ReturnsRoleInUseWithCount()
    {
        SetupRole(Role("role-1", "Support", false, 3));

        var result = await DeleteHandler().HandleAsync(new DeleteRoleCommand("role-1", "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.RoleInUse, result.Code);
        Assert.Contains("3", result.Error);
        roleService.Verify(service => service.DeleteRoleAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_UnusedCustomRole_DeletesAndInvalidatesCache()
    {
        SetupRole(Role("role-1", "Support"));
        roleService.Setup(service => service.DeleteRoleAsync("role-1", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());

        var result = await DeleteHandler().HandleAsync(new DeleteRoleCommand("role-1", "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        permissions.Verify(service => service.Invalidate(), Times.Once);
    }

    [Fact]
    public async Task Delete_MissingRole_ReturnsNotFound()
    {
        var result = await DeleteHandler().HandleAsync(new DeleteRoleCommand("missing", "admin-1", [Roles.Admin], null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }

    [Fact]
    public async Task GetMyPermissions_ForAdmin_ReportsIsAdmin()
    {
        permissions.Setup(service => service.GetUserPermissionsAsync(
                "admin-1", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PermissionsResponse(true, Permissions.All, []));

        var result = await new GetMyPermissionsQueryHandler(permissions.Object)
            .HandleAsync(new GetMyPermissionsQuery("admin-1", [Roles.Admin]), CancellationToken.None);

        Assert.True(result.Value!.IsAdmin);
        Assert.Equal(Permissions.All, result.Value.Permissions);
    }
}
