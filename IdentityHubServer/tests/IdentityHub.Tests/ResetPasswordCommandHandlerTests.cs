using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class ResetPasswordCommandHandlerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();

    private ResetPasswordCommandHandler CreateHandler() => new(
        accountService.Object, credentialService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new SessionFakes(), new SessionFakes(),
        new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object), telemetry.Metrics);

    [Fact]
    public async Task ResetPassword_WithValidToken_ChangesPasswordAndRevokesRefreshTokens()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.ResetPasswordAsync(user.Id, "valid-token", "NewPassword1"))
            .ReturnsAsync(Result.Success());

        var result = await CreateHandler().HandleAsync(
            new ResetPasswordCommand(user.Email, "valid-token", "NewPassword1", null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        credentialService.Verify(service => service.ResetPasswordAsync(user.Id, "valid-token", "NewPassword1"), Times.Once);
        refreshTokens.Verify(
            repository => repository.RevokeAllForUserAsync(user.Id, It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("reset", telemetry.Single(MetricNames.PasswordChanges).Tag(MetricNames.SourceTag));
    }

    [Fact]
    public async Task ResetPassword_WithInvalidToken_ReturnsInvalidResetTokenAndRevokesNothing()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.ResetPasswordAsync(user.Id, "bad-token", "NewPassword1"))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken));

        var result = await CreateHandler().HandleAsync(
            new ResetPasswordCommand(user.Email, "bad-token", "NewPassword1", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidResetToken, result.Code);
        refreshTokens.Verify(
            repository => repository.RevokeAllForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(telemetry.Of(MetricNames.PasswordChanges));
    }

    [Fact]
    public async Task ResetPassword_WithPasswordRejectedByIdentity_ReturnsValidationError()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.ResetPasswordAsync(user.Id, "valid-token", "weakpassword"))
            .ReturnsAsync(Result.Failure(ErrorKind.Validation, "Passwords must have at least one uppercase ('A'-'Z').", ErrorCodes.PasswordPolicy));

        var result = await CreateHandler().HandleAsync(
            new ResetPasswordCommand(user.Email, "valid-token", "weakpassword", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.PasswordPolicy, result.Code);
        Assert.Equal("Passwords must have at least one uppercase ('A'-'Z').", result.Error);
        refreshTokens.Verify(
            repository => repository.RevokeAllForUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    public void Dispose() => telemetry.Dispose();
}
