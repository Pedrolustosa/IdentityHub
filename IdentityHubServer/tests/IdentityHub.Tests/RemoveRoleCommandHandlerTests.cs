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

    private RemoveRoleCommandHandler CreateHandler() => new(identity.Object, audit.Object);

    [Fact]
    public async Task RemoveOwnAdminRole_ReturnsSelfRoleRemoval()
    {
        var result = await CreateHandler().HandleAsync(
            new RemoveRoleCommand("admin-1", "Admin", "admin-1", null, null), CancellationToken.None);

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
            new RemoveRoleCommand("admin-2", "Admin", "admin-1", null, null), CancellationToken.None);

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
            new RemoveRoleCommand("admin-2", "Admin", "admin-1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(service => service.RemoveFromRoleAsync("admin-2", "Admin"), Times.Once);
    }
}
