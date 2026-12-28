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

public class TwoFactorLoginCommandHandlerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private const string ValidCode = "123456";
    private const string RecoveryCode = "ABCDE-12345";

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<ITwoFactorService> twoFactorService = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<ITokenService> tokens = TestData.TokenService();
    private readonly List<AuditEntry> recorded = [];
    private readonly Mock<ILoginThrottle> throttle = TestData.LoginThrottle();
    private readonly UserDto user = TestData.User() with { TwoFactorEnabled = true };

    public TwoFactorLoginCommandHandlerTests()
    {
        accountService.Setup(service => service.FindByIdAsync(user.Id)).ReturnsAsync(user);
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);
        twoFactorService.Setup(service => service.VerifyAuthenticatorCodeAsync(user.Id, ValidCode)).ReturnsAsync(true);
        audit.Setup(service => service.RecordAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback<AuditEntry, CancellationToken>((entry, _) => recorded.Add(entry))
            .Returns(Task.CompletedTask);
    }

    private TwoFactorLoginCommandHandler CreateHandler()
    {
        var issuer = new AuthTokenIssuer(tokens.Object, refreshTokens.Object, TimeProvider.System);
        return new TwoFactorLoginCommandHandler(
            accountService.Object, twoFactorService.Object, tokens.Object, issuer, refreshTokens.Object, audit.Object, throttle.Object, telemetry.Metrics);
    }

    private static TwoFactorLoginCommand Command(string? code = ValidCode, string? recoveryCode = null, string challenge = TestData.ChallengeToken)
    {
        return new TwoFactorLoginCommand(challenge, code, recoveryCode, "agent", "127.0.0.1");
    }

    [Fact]
    public async Task ValidCode_IssuesTokensAndResetsFailures()
    {
        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("access-token", result.Value!.AccessToken);
        Assert.Equal("new-refresh-token", result.Value.RefreshToken);
        throttle.Verify(
            service => service.RecordSuccessAsync(LoginThrottleSubject.ForUser(user.Id), It.IsAny<CancellationToken>()),
            Times.Once);
        refreshTokens.Verify(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(AuditAction.LoginSuccess, Assert.Single(recorded).Action);
    }

    [Fact]
    public async Task InvalidCode_ReturnsErrorAndCountsFailure()
    {
        var result = await CreateHandler().HandleAsync(Command("654321"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, result.Code);
        throttle.Verify(
            service => service.RecordFailureAsync(LoginThrottleSubject.ForUser(user.Id), It.IsAny<CancellationToken>()),
            Times.Once);
        refreshTokens.Verify(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Never);

        var entry = Assert.Single(recorded);
        Assert.Equal(AuditAction.TwoFactorLoginFailed, entry.Action);
        Assert.DoesNotContain("654321", entry.ToString());
        telemetry.Single(MetricNames.TwoFactorFailures);
    }

    [Theory]
    [InlineData("tampered-token")]
    [InlineData("")]
    public async Task InvalidChallenge_ReturnsInvalidChallenge(string challenge)
    {
        var result = await CreateHandler().HandleAsync(Command(challenge: challenge), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        Assert.Equal(ErrorCodes.InvalidChallenge, result.Code);
        throttle.Verify(
            service => service.RecordFailureAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ChallengeForUserWithoutTwoFactor_ReturnsInvalidChallenge()
    {
        accountService.Setup(service => service.FindByIdAsync(user.Id)).ReturnsAsync(user with { TwoFactorEnabled = false });

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorCodes.InvalidChallenge, result.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChallengeOfAnOlderTokenVersion_AnswersLikeAnInvalidOne(bool active)
    {
        accountService.Setup(service => service.FindByIdAsync(user.Id))
            .ReturnsAsync(user with { TokenVersion = user.TokenVersion + 1 });
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(active);

        var invalid = await CreateHandler().HandleAsync(Command(challenge: "tampered-token"), CancellationToken.None);
        var outdated = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorCodes.InvalidChallenge, outdated.Code);
        Assert.Equal((invalid.Kind, invalid.Code, invalid.Error), (outdated.Kind, outdated.Code, outdated.Error));
        Assert.Empty(recorded);
        twoFactorService.Verify(
            service => service.VerifyAuthenticatorCodeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RecoveryCode_WorksOnlyOnce()
    {
        twoFactorService.SetupSequence(service => service.RedeemRecoveryCodeAsync(user.Id, RecoveryCode))
            .ReturnsAsync(true)
            .ReturnsAsync(false);

        var first = await CreateHandler().HandleAsync(Command(null, RecoveryCode), CancellationToken.None);
        var second = await CreateHandler().HandleAsync(Command(null, RecoveryCode), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, second.Code);
        Assert.DoesNotContain(recorded, entry => entry.ToString().Contains(RecoveryCode));
    }

    [Fact]
    public async Task BlockedUser_IsRejectedWithoutCheckingCode()
    {
        throttle.Setup(service => service.GetBlockAsync(LoginThrottleSubject.ForUser(user.Id), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeSpan.FromMinutes(5));

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorKind.TooManyRequests, result.Kind);
        Assert.Equal(ErrorCodes.LoginTemporarilyBlocked, result.Code);
        Assert.Equal(TimeSpan.FromMinutes(5), result.RetryAfter);
        twoFactorService.Verify(service => service.VerifyAuthenticatorCodeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeactivatedUser_IsRejected()
    {
        accountService.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(ErrorCodes.AccountDeactivated, result.Code);
        twoFactorService.Verify(service => service.VerifyAuthenticatorCodeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ValidCode_RecordsNoTwoFactorFailure()
    {
        Assert.True((await CreateHandler().HandleAsync(Command(), CancellationToken.None)).IsSuccess);

        Assert.Empty(telemetry.Of(MetricNames.TwoFactorFailures));
        Assert.Empty(telemetry.Of(MetricNames.Logins));
    }

    public void Dispose() => telemetry.Dispose();
}
