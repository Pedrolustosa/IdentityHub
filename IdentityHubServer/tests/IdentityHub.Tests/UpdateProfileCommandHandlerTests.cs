using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using Moq;

namespace IdentityHub.Tests;

public class UpdateProfileCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();

    private UpdateProfileCommandHandler CreateHandler() => new(identity.Object, new SessionFakes(), new SessionFakes(), new FakeAuditedTransaction(audit.Object));

    [Fact]
    public async Task UpdateProfile_WithoutNewPassword_OnlyUpdatesProfile()
    {
        var user = TestData.User();
        identity.Setup(service => service.UpdateProfileAsync("user-1", "New Name", "+5581988888888"))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", "+5581988888888", null, null, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(
            service => service.ChangePasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateProfile_WithNewPasswordAndNoCurrentPassword_ReturnsValidationError()
    {
        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", null, null, "NewPassword1", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        identity.Verify(
            service => service.UpdateProfileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateProfile_WhenPasswordChangeFails_DoesNotUpdateProfile()
    {
        identity.Setup(service => service.ChangePasswordAsync("user-1", "wrong", "NewPassword1"))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Incorrect password."));

        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", null, "wrong", "NewPassword1", null, null), CancellationToken.None);

        Assert.False(result.IsSuccess);
        identity.Verify(
            service => service.UpdateProfileAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateProfile_WithValidPasswordChange_ChangesPasswordThenUpdatesProfile()
    {
        var user = TestData.User();
        identity.Setup(service => service.ChangePasswordAsync("user-1", "Password1", "NewPassword1"))
            .ReturnsAsync(Result.Success());
        identity.Setup(service => service.UpdateProfileAsync("user-1", "New Name", null))
            .ReturnsAsync(Result<UserDto>.Success(user));

        var result = await CreateHandler().HandleAsync(
            new UpdateProfileCommand("user-1", "New Name", null, "Password1", "NewPassword1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(service => service.ChangePasswordAsync("user-1", "Password1", "NewPassword1"), Times.Once);
    }
}
