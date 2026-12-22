using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Telemetry;
using Moq;

namespace IdentityHub.Tests;

public class RemoveRoleCommandHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IPrivilegePolicy> privilege = new();
    private readonly Mock<IAuditService> audit = new();

    public RemoveRoleCommandHandlerTests()
    {
        privilege.Setup(policy => policy.EnsureCanModifyUserAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        privilege.Setup(policy => policy.EnsureOwnsAsync(
                It.IsAny<PrivilegeActor>(), It.IsAny<IEnumerable<string>>(), It.IsAny<PrivilegeOperation>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
    }

    private RemoveRoleCommandHandler CreateHandler() => new(
        accountService.Object, Mock.Of<IPermissionService>(), privilege.Object, new SessionFakes(), new SessionFakes(),
        new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    private static RemoveRoleCommand Command(
        string userId, string role, string actor, bool actorIsAdmin) =>
        new(userId, role, actor, actorIsAdmin ? ["Admin"] : ["User"], actorIsAdmin, null, null);

    [Fact]
    public async Task RemoveOwnAdminRole_ReturnsSelfRoleRemoval()
    {
        var result = await CreateHandler().HandleAsync(
            Command("admin-1", "Admin", "admin-1", true), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.SelfRoleRemoval, result.Code);
        accountService.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveAdminRole_FromLastActiveAdmin_ReturnsLastAdmin()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Other Admin", "other@identityhub.dev", null, ["Admin"]));
        accountService.Setup(service => service.CountActiveAdminsAsync("admin-2")).ReturnsAsync(0);

        var result = await CreateHandler().HandleAsync(
            Command("admin-2", "Admin", "admin-1", true), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.LastAdmin, result.Code);
        accountService.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveAdminRole_WhenOtherAdminsExist_RemovesRole()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Other Admin", "other@identityhub.dev", null, ["Admin"]));
        accountService.Setup(service => service.CountActiveAdminsAsync("admin-2")).ReturnsAsync(1);
        accountService.Setup(service => service.RemoveFromRoleAsync("admin-2", "Admin")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            Command("admin-2", "Admin", "admin-1", true), CancellationToken.None);

        Assert.True(result.IsSuccess);
        accountService.Verify(service => service.RemoveFromRoleAsync("admin-2", "Admin"), Times.Once);
    }

    [Fact]
    public async Task RemoveAdminRole_ByNonAdmin_ReturnsAdminRoleRestricted()
    {
        var result = await CreateHandler().HandleAsync(
            Command("admin-2", "admin", "manager-1", false), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.AdminRoleRestricted, result.Code);
        accountService.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveUnknownRole_ReturnsNotFound()
    {
        accountService.Setup(service => service.RemoveFromRoleAsync("user-1", "Ghost"))
            .ReturnsAsync(Result.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound));

        var result = await CreateHandler().HandleAsync(
            Command("user-1", "Ghost", "manager-1", false), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }
}
