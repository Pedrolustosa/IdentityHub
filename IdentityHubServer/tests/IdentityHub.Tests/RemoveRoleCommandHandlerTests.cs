using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using Moq;

namespace IdentityHub.Tests;

public class RemoveRoleCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private RemoveRoleCommandHandler CreateHandler() => new(identity.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    [Fact]
    public async Task RemoveOwnAdminRole_ReturnsSelfRoleRemoval()
    {
        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("admin-1", "Admin", "admin-1", true, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.SelfRoleRemoval, result.Code);
        identity.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveAdminRole_FromLastActiveAdmin_ReturnsLastAdmin()
    {
        identity.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Other Admin", "other@identityhub.dev", null, ["Admin"]));
        identity.Setup(service => service.CountActiveAdminsAsync("admin-2")).ReturnsAsync(0);

        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("admin-2", "Admin", "admin-1", true, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.LastAdmin, result.Code);
        identity.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveAdminRole_WhenOtherAdminsExist_RemovesRole()
    {
        identity.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Other Admin", "other@identityhub.dev", null, ["Admin"]));
        identity.Setup(service => service.CountActiveAdminsAsync("admin-2")).ReturnsAsync(1);
        identity.Setup(service => service.RemoveFromRoleAsync("admin-2", "Admin")).ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("admin-2", "Admin", "admin-1", true, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(service => service.RemoveFromRoleAsync("admin-2", "Admin"), Times.Once);
    }

    [Fact]
    public async Task RemoveAdminRole_ByNonAdmin_ReturnsAdminRoleRestricted()
    {
        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("admin-2", "admin", "manager-1", false, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.AdminRoleRestricted, result.Code);
        identity.Verify(service => service.RemoveFromRoleAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RemoveUnknownRole_ReturnsNotFound()
    {
        identity.Setup(service => service.RemoveFromRoleAsync("user-1", "Ghost"))
            .ReturnsAsync(Result.Failure(ErrorKind.NotFound, "Role not found."));

        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("user-1", "Ghost", "manager-1", false, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.NotFound, result.Kind);
    }
}
