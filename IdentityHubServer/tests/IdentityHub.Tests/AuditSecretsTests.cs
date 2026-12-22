using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class AuditSecretsTests
{
    private const string CurrentPassword = "Current-Secret-1";
    private const string NewPassword = "Brand-New-Secret-2";
    private const string ResetToken = "CfDJ8-reset-token-value";

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IProfileService> profileService = new();
    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly List<AuditEntry> recorded = [];

    public AuditSecretsTests()
    {
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => recorded.Add(entry));
    }

    private void AssertNoSecrets()
    {
        Assert.NotEmpty(recorded);

        foreach (var entry in recorded)
        {
            var text = entry.ToString();
            Assert.DoesNotContain(CurrentPassword, text);
            Assert.DoesNotContain(NewPassword, text);
            Assert.DoesNotContain(ResetToken, text);
        }
    }

    [Fact]
    public async Task ProfileUpdate_RecordsFieldNamesOnly()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByIdAsync(user.Id)).ReturnsAsync(user);
        profileService.Setup(service => service.UpdateProfileAsync(user.Id, "New Name", user.PhoneNumber))
            .ReturnsAsync(Result<UserDto>.Success(user with { FullName = "New Name" }));

        await new UpdateProfileCommandHandler(accountService.Object, profileService.Object, new FakeAuditedTransaction(audit.Object)).HandleAsync(
            new UpdateProfileCommand(user.Id, "New Name", user.PhoneNumber, null, null),
            CancellationToken.None);

        AssertNoSecrets();
        var entry = Assert.Single(recorded);
        Assert.Equal(AuditAction.ProfileUpdated, entry.Action);
        Assert.Equal("fullName", entry.Details);
        Assert.DoesNotContain(
            typeof(UpdateProfileCommandHandler).GetConstructors().Single().GetParameters(),
            parameter => parameter.ParameterType == typeof(ICredentialService));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResetPassword_NeverRecordsTokenOrPassword(bool succeeds)
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.ResetPasswordAsync(user.Id, ResetToken, NewPassword))
            .ReturnsAsync(succeeds
                ? Result.Success()
                : Result.Failure(ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken));

        await new ResetPasswordCommandHandler(
            accountService.Object, credentialService.Object, refreshTokens.Object, new SessionFakes(), new SessionFakes(), new SessionFakes(), new SessionFakes(),
            new FakeAuditedTransaction(audit.Object), new AuditFailureRecorder(audit.Object), TestMetrics.None).HandleAsync(
            new ResetPasswordCommand(user.Email, ResetToken, NewPassword, null, null), CancellationToken.None);

        AssertNoSecrets();
        Assert.Equal(succeeds, Assert.Single(recorded).Succeeded);
    }

    [Fact]
    public async Task LoginFailure_NeverRecordsThePassword()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, NewPassword)).ReturnsAsync(false);
        var issuer = new Application.Features.Auth.AuthTokenIssuer(
            TestData.TokenService().Object, refreshTokens.Object, TimeProvider.System);

        await new LoginCommandHandler(
                accountService.Object, credentialService.Object, TestData.TokenService().Object, issuer, refreshTokens.Object, audit.Object,
                Mock.Of<IRegistrationPolicy>(), TestData.LoginThrottle().Object, TestMetrics.None,
                Options.Create(new LoginThrottleOptions()), NullLogger<LoginCommandHandler>.Instance).HandleAsync(
            new LoginCommand(user.Email, NewPassword, null, null), CancellationToken.None);

        AssertNoSecrets();
    }
}
