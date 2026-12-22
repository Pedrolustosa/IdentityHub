using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Telemetry;
using Moq;

namespace IdentityHub.Tests;

public class SetUserStatusCommandHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IPrivilegePolicy> privilege = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();

    public SetUserStatusCommandHandlerTests()
    {
        privilege.Setup(policy => policy.EnsureCanModifyUserAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        privilege.Setup(policy => policy.EnsureCanManageUserAsync(
                It.IsAny<PrivilegeActor>(), It.IsAny<string>(), It.IsAny<PrivilegeOperation>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
    }

    private SetUserStatusCommandHandler CreateHandler() => new(
        accountService.Object, privilege.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new SessionFakes(), new SessionFakes(),
        new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object));

    private static SetUserStatusCommand Command(string userId, bool isActive, string actor) =>
        new(userId, isActive, actor, ["Admin"], true, null, null);

    private static UserListItemDto Item(bool isActive) =>
        new("user-1", "Test User", "test@identityhub.dev", null, ["User"], isActive);

    [Fact]
    public async Task Deactivate_Self_ReturnsSelfDeactivation()
    {
        var result = await CreateHandler().HandleAsync(
            Command("admin-1", false, "admin-1"), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.SelfDeactivation, result.Code);
        accountService.Verify(service => service.SetActiveAsync(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task Deactivate_LastActiveAdmin_ReturnsLastAdmin()
    {
        accountService.Setup(service => service.FindByIdAsync("admin-2"))
            .ReturnsAsync(new UserDto("admin-2", "Other Admin", "other@identityhub.dev", null, ["Admin"]));
        accountService.Setup(service => service.CountActiveAdminsAsync("admin-2")).ReturnsAsync(0);

        var result = await CreateHandler().HandleAsync(
            Command("admin-2", false, "admin-1"), CancellationToken.None);

        Assert.Equal(ErrorKind.Conflict, result.Kind);
        Assert.Equal(ErrorCodes.LastAdmin, result.Code);
        accountService.Verify(service => service.SetActiveAsync(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task Deactivate_ValidUser_RevokesRefreshTokens()
    {
        accountService.Setup(service => service.FindByIdAsync("user-1")).ReturnsAsync(TestData.User());
        accountService.Setup(service => service.SetActiveAsync("user-1", false))
            .ReturnsAsync(Result<UserListItemDto>.Success(Item(false)));

        var result = await CreateHandler().HandleAsync(
            Command("user-1", false, "admin-1"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.IsActive);
        refreshTokens.Verify(
            repository => repository.RevokeAllForUserAsync("user-1", It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Activate_ValidUser_ReturnsActiveUser()
    {
        accountService.Setup(service => service.SetActiveAsync("user-1", true))
            .ReturnsAsync(Result<UserListItemDto>.Success(Item(true)));

        var result = await CreateHandler().HandleAsync(
            Command("user-1", true, "admin-1"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.IsActive);
        refreshTokens.Verify(
            repository => repository.RevokeAllForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
