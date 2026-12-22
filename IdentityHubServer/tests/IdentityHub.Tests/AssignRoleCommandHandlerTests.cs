using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class AssignRoleCommandHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IRoleService> roleService = new();
    private readonly Mock<IPrivilegePolicy> privilege = new();
    private readonly Mock<IAuditService> audit = new();

    public AssignRoleCommandHandlerTests()
    {
        privilege.Setup(policy => policy.EnsureCanModifyUserAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        privilege.Setup(policy => policy.EnsureCanGrantPermanentlyAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<IEnumerable<string>>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
    }

    private AssignRoleCommandHandler CreateHandler() => new(
        accountService.Object, roleService.Object, privilege.Object, new SessionFakes(), new SessionFakes(),
        new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    private static AssignRoleCommand Command(
        string userId, string role, string actor, bool actorIsAdmin, string? agent = null, string? ip = null) =>
        new(userId, role, actor, actorIsAdmin ? ["Admin"] : ["User"], actorIsAdmin, agent, ip);

    [Fact]
    public async Task AssignRole_RecordsRoleAssignedWithAdminAsActorAndUserAsTarget()
    {
        accountService.Setup(service => service.AddToRoleAsync("user-1", "Admin")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            Command("user-1", "Admin", "admin-1", true, "agent", "203.0.113.10"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RoleAssigned
                    && entry.ActorUserId == "admin-1"
                    && entry.TargetUserId == "user-1"
                    && entry.Details == "Admin"
                    && entry.Succeeded
                    && entry.IpAddress == "203.0.113.10"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AssignRole_WithUnknownRole_ReturnsNotFoundAndRecordsFailure()
    {
        roleService.Setup(service => service.ListRolesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await CreateHandler().HandleAsync(
            Command("user-1", "Owner", "admin-1", true), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.RoleAssigned && !entry.Succeeded && entry.Details == "Owner: role_not_found"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AssignCustomRole_ByName_AddsRole()
    {
        roleService.Setup(service => service.ListRolesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RoleDto("role-1", "Support", null, false, 0, [Permissions.UsersRead])]);
        accountService.Setup(service => service.AddToRoleAsync("user-1", "Support")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            Command("user-1", "Support", "manager-1", false), CancellationToken.None);

        Assert.True(result.IsSuccess);
        accountService.Verify(service => service.AddToRoleAsync("user-1", "Support"), Times.Once);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("admin")]
    public async Task AssignAdminRole_ByNonAdmin_ReturnsAdminRoleRestricted(string role)
    {
        var result = await CreateHandler().HandleAsync(
            Command("user-1", role, "manager-1", false), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.AdminRoleRestricted, result.Code);
        accountService.Verify(service => service.AddToRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
