using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class LoginCommandHandlerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<ICredentialService> credentialService = new();
    private readonly Mock<IAuditService> audit = new();
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0.0.0 Safari/537.36";
    private const string IpAddress = "203.0.113.10";

    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<ITokenService> tokens = TestData.TokenService();
    private readonly Mock<IRegistrationPolicy> registration = new();
    private readonly Mock<ILoginThrottle> throttle = TestData.LoginThrottle();

    private LoginCommandHandler CreateHandler()
    {
        var issuer = new AuthTokenIssuer(tokens.Object, refreshTokens.Object, TimeProvider.System);
        return new LoginCommandHandler(
            accountService.Object, credentialService.Object, tokens.Object, issuer, refreshTokens.Object, audit.Object, registration.Object,
            throttle.Object, telemetry.Metrics);
    }

    [Fact]
    public async Task Login_WithoutTwoFactor_ReturnsTokensDirectly()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.RequiresTwoFactor);
        Assert.Null(result.Value.ChallengeToken);
        Assert.NotNull(result.Value.Auth);
        tokens.Verify(service => service.CreateChallengeToken(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Login_WithTwoFactorEnabled_ReturnsChallengeWithoutSessionTokens()
    {
        var user = TestData.User() with { TwoFactorEnabled = true };
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.RequiresTwoFactor);
        Assert.Equal(TestData.ChallengeToken, result.Value.ChallengeToken);
        Assert.Null(result.Value.Auth);
        tokens.Verify(service => service.CreateAccessToken(It.IsAny<UserDto>(), It.IsAny<Guid>()), Times.Never);
        refreshTokens.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Never);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Login_WithTwoFactorEnabledAndDeactivatedAccount_IsBlockedBeforeSecondFactor()
    {
        var user = TestData.User() with { TwoFactorEnabled = true };
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.Equal(ErrorCodes.AccountDeactivated, result.Code);
        tokens.Verify(service => service.CreateChallengeToken(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        accountService.Setup(service => service.FindByEmailAsync("test@identityhub.dev"))
            .ReturnsAsync((IdentityHub.Application.Dtos.UserDto?)null);

        var result = await CreateHandler().HandleAsync(
            new LoginCommand("test@identityhub.dev", "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "wrong")).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "wrong", UserAgent, IpAddress), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokensAndPersistsRefreshToken()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("access-token", result.Value!.Auth!.AccessToken);
        Assert.Equal("new-refresh-token", result.Value.Auth!.RefreshToken);
        refreshTokens.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_WithDeactivatedAccount_ReturnsForbiddenWithCode()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.Equal(ErrorKind.Forbidden, result.Kind);
        Assert.Equal(ErrorCodes.AccountDeactivated, result.Code);
        refreshTokens.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Login_WithValidCredentials_CreatesSessionToken()
    {
        var user = TestData.User();
        RefreshToken? created = null;
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);
        refreshTokens.Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback((RefreshToken token, CancellationToken _) => created = token);

        await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.SessionId);
        Assert.Equal(UserAgent, created.UserAgent);
        Assert.Equal(IpAddress, created.IpAddress);
    }

    [Fact]
    public async Task Login_WithValidCredentials_RecordsLoginSuccess()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.LoginSuccess
                    && entry.Succeeded
                    && entry.ActorUserId == user.Id
                    && entry.IpAddress == IpAddress
                    && entry.UserAgent == UserAgent),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Login_WithWrongPassword_RecordsLoginFailedWithoutThePassword()
    {
        var user = TestData.User();
        AuditEntry? recorded = null;
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Wrong-Secret-9")).ReturnsAsync(false);
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => recorded = entry);

        await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Wrong-Secret-9", UserAgent, IpAddress), CancellationToken.None);

        Assert.NotNull(recorded);
        Assert.Equal(AuditAction.LoginFailed, recorded.Action);
        Assert.False(recorded.Succeeded);
        Assert.Equal("invalid_credentials", recorded.Details);
        Assert.DoesNotContain("Wrong-Secret-9", recorded.ToString());
    }

    [Fact]
    public async Task Login_WithUnknownEmail_RecordsLoginFailedWithoutActorId()
    {
        accountService.Setup(service => service.FindByEmailAsync("ghost@identityhub.dev")).ReturnsAsync((UserDto?)null);

        await CreateHandler().HandleAsync(
            new LoginCommand("ghost@identityhub.dev", "Password1", UserAgent, IpAddress), CancellationToken.None);

        audit.Verify(
            service => service.RecordAsync(
                It.Is<AuditEntry>(entry =>
                    entry.Action == AuditAction.LoginFailed
                    && entry.ActorUserId == null
                    && entry.ActorEmail == "ghost@identityhub.dev"
                    && !entry.Succeeded),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Login_WhenAuditServiceThrows_StillSucceeds()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Audit storage unavailable."));

        var result = await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("access-token", result.Value!.Auth!.AccessToken);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("unknown_email")]
    [InlineData("invalid_credentials")]
    [InlineData("locked")]
    [InlineData("inactive")]
    [InlineData("two_factor_required")]
    [InlineData("email_not_confirmed")]
    public async Task Login_RecordsExactlyOneMeasurementWithTheFinalResult(string scenario)
    {
        var user = TestData.User() with { TwoFactorEnabled = scenario == "two_factor_required" };
        accountService.Setup(service => service.FindByEmailAsync(user.Email))
            .ReturnsAsync(scenario == "unknown_email" ? null : user);
        if (scenario == "locked")
        {
            throttle.Setup(service => service.GetBlockAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(TimeSpan.FromMinutes(1));
        }

        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1"))
            .ReturnsAsync(scenario != "invalid_credentials");
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(scenario != "inactive");
        registration.SetupGet(policy => policy.RequireEmailConfirmation).Returns(scenario == "email_not_confirmed");

        await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        var expected = scenario == "unknown_email" ? "invalid_credentials" : scenario;
        Assert.Equal(expected, telemetry.Single(MetricNames.Logins).Tag(MetricNames.ResultTag));
        var duration = telemetry.Single(MetricNames.LoginDuration);
        Assert.Equal(expected, duration.Tag(MetricNames.ResultTag));
        Assert.True(duration.Value >= 0);
        credentialService.Verify(
            service => service.VerifyDecoyPassword(It.IsAny<string>()),
            scenario is "unknown_email" ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task Login_WhileBlocked_NeitherLooksUpTheUserNorChecksAPassword()
    {
        throttle.Setup(service => service.GetBlockAsync(
                LoginThrottleSubject.ForIdentifier("Someone@Example.Test"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeSpan.FromSeconds(42));

        var result = await CreateHandler().HandleAsync(
            new LoginCommand("someone@example.test", "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.Equal(ErrorKind.TooManyRequests, result.Kind);
        Assert.Equal(ErrorCodes.LoginTemporarilyBlocked, result.Code);
        Assert.Equal(TimeSpan.FromSeconds(42), result.RetryAfter);
        Assert.Empty(accountService.Invocations);
        Assert.Empty(credentialService.Invocations);
        Assert.Empty(audit.Invocations);
        throttle.Verify(
            service => service.RecordFailureAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Login_ThatStartsABlock_AuditsItOnceWithoutTheTypedIdentifier()
    {
        var recorded = new List<AuditEntry>();
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEntry, CancellationToken>((entry, _) => recorded.Add(entry))
            .Returns(Task.CompletedTask);
        throttle.Setup(service => service.RecordFailureAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LoginThrottleFailure(true, TimeSpan.FromMinutes(1)));

        await CreateHandler().HandleAsync(
            new LoginCommand("ghost@example.test", "Password1", UserAgent, IpAddress), CancellationToken.None);

        var blocked = Assert.Single(recorded, entry => entry.Action == AuditAction.LoginBlocked);
        Assert.DoesNotContain("ghost@example.test", blocked.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_Success_ClearsTheIdentifierForThatOrigin()
    {
        var user = TestData.User();
        accountService.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        credentialService.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        await CreateHandler().HandleAsync(
            new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        throttle.Verify(
            service => service.RecordSuccessAsync(LoginThrottleSubject.ForIdentifier(user.Email), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    public void Dispose() => telemetry.Dispose();
}
