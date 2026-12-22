using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using Moq;

namespace IdentityHub.Tests;

public class ForgotPasswordCommandHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IEmailDispatcher> email = new();

    private ForgotPasswordCommandHandler CreateHandler() => new(accountService.Object, credentialService.Object, email.Object, audit.Object);

    [Fact]
    public async Task ForgotPassword_WithUnknownEmail_ReturnsSuccessWithoutSendingEmail()
    {
        accountService.Setup(service => service.FindByEmailAsync("unknown@identityhub.dev")).ReturnsAsync((UserDto?)null);

        var result = await CreateHandler().HandleAsync(
            new ForgotPasswordCommand("unknown@identityhub.dev", "en", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        credentialService.Verify(service => service.GeneratePasswordResetTokenAsync(It.IsAny<string>()), Times.Never);
        email.Verify(service => service.Enqueue(It.IsAny<EmailMessage>()), Times.Never);
    }

    [Fact]
    public async Task ForgotPassword_WithExistingEmail_GeneratesTokenAndSendsEmailInRequestedLanguage()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.GeneratePasswordResetTokenAsync(user.Id)).ReturnsAsync("reset-token");

        var result = await CreateHandler().HandleAsync(new ForgotPasswordCommand(user.Email, "pt", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        email.Verify(
            service => service.Enqueue(EmailMessage.PasswordReset(user.Email, "reset-token", "pt")), Times.Once);
    }
}
