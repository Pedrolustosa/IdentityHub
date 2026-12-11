using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using Moq;

namespace IdentityHub.Tests;

public class ForgotPasswordCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IEmailService> email = new();

    private ForgotPasswordCommandHandler CreateHandler() => new(identity.Object, email.Object, audit.Object);

    [Fact]
    public async Task ForgotPassword_WithUnknownEmail_ReturnsSuccessWithoutSendingEmail()
    {
        identity.Setup(service => service.FindByEmailAsync("unknown@identityhub.dev")).ReturnsAsync((UserDto?)null);

        var result = await CreateHandler().HandleAsync(
            new ForgotPasswordCommand("unknown@identityhub.dev", "en", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        identity.Verify(service => service.GeneratePasswordResetTokenAsync(It.IsAny<string>()), Times.Never);
        email.Verify(
            service => service.SendPasswordResetAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_WithExistingEmail_GeneratesTokenAndSendsEmailInRequestedLanguage()
    {
        var user = TestData.User();
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.GeneratePasswordResetTokenAsync(user.Id)).ReturnsAsync("reset-token");

        var result = await CreateHandler().HandleAsync(new ForgotPasswordCommand(user.Email, "pt", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        email.Verify(
            service => service.SendPasswordResetAsync(user.Email, "reset-token", "pt", It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
