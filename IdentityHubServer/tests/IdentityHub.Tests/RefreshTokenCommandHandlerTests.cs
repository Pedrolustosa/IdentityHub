using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Domain.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class RefreshTokenCommandHandlerTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();
    private readonly Mock<IAuditedTransaction> transaction = new();
    private readonly Mock<ISessionInvalidator> sessions = new();
    private readonly FakeTimeProvider time = new();

    public RefreshTokenCommandHandlerTests()
    {
        accountService.Setup(service => service.IsActiveAsync(It.IsAny<string>())).ReturnsAsync(true);
        refreshTokens.Setup(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private RefreshTokenReuseProtector CreateReuseProtector() =>
        new(
            refreshTokens.Object,
            transaction.Object,
            sessions.Object,
            telemetry.Metrics,
            NullLogger<RefreshTokenReuseProtector>.Instance);

    private RefreshTokenCommandHandler CreateHandler(int graceSeconds = 10)
    {
        var issuer = new AuthTokenIssuer(TestData.TokenService().Object, refreshTokens.Object, time);
        return new RefreshTokenCommandHandler(
            accountService.Object,
            issuer,
            refreshTokens.Object,
            audit.Object,
            CreateReuseProtector(),
            Options.Create(new AuthOptions { RefreshTokenReuseGraceSeconds = graceSeconds }),
            time,
            telemetry.Metrics,
            NullLogger<RefreshTokenCommandHandler>.Instance);
    }

    private static (RefreshToken Entity, string Plaintext) StoredToken(
        DateTime expiresAt, DateTime? revokedAt = null, Guid? replacedBy = null, DateTime? replacedAt = null)
    {
        const string plaintext = "old-refresh-token";
        var entity = TestEntities.RefreshToken(
            id: Guid.NewGuid(),
            userId: "user-1",
            sessionId: Guid.NewGuid(),
            tokenHash: RefreshTokenHasher.Hash(plaintext),
            createdAt: DateTime.UtcNow.AddDays(-1),
            expiresAt: expiresAt,
            revokedAt: revokedAt,
            replacedByTokenId: replacedBy,
            replacedAt: replacedAt);

        return (entity, plaintext);
    }

    [Fact]
    public async Task Refresh_WithUnknownToken_ReturnsUnauthorized()
    {
        refreshTokens.Setup(repository => repository.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand("missing", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        Assert.Equal("invalid", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
    }

    [Fact]
    public async Task Refresh_WithRevokedToken_ReturnsUnauthorized()
    {
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddDays(1), DateTime.UtcNow);
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        transaction.VerifyNoOtherCalls();
        Assert.Equal("invalid", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
    }

    [Fact]
    public async Task Refresh_WithActiveToken_RotatesToken()
    {
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        accountService.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-refresh-token", result.Value!.RefreshToken);
        Assert.NotNull(stored.RevokedAt);
        Assert.NotNull(stored.ReplacedByTokenId);
        Assert.NotNull(stored.ReplacedAt);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.TokenRefreshed),
            It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("success", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Refresh_OfAnInactiveUserOrAlreadyRevokedToken_ReturnsUnauthorized(bool active, bool saved)
    {
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        refreshTokens.Setup(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(saved);
        accountService.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());
        accountService.Setup(service => service.IsActiveAsync(stored.UserId)).ReturnsAsync(active);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        audit.VerifyNoOtherCalls();
        Assert.Equal("invalid", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
    }

    [Fact]
    public async Task Refresh_WithActiveToken_KeepsSessionAndUpdatesLastUsedAt()
    {
        var sessionId = Guid.NewGuid();
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddDays(1));
        stored.Set(item => item.SessionId, sessionId);
        stored.Set(item => item.UserAgent, "old-agent");
        stored.Set(item => item.IpAddress, "203.0.113.10");
        stored.Set(item => item.LastUsedAt, DateTime.UtcNow.AddHours(-2));
        RefreshToken? created = null;
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        refreshTokens.Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback((RefreshToken token, CancellationToken _) => created = token);
        accountService.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var before = time.GetUtcNow().UtcDateTime;
        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, "new-agent", null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(created);
        Assert.Equal(sessionId, created.SessionId);
        Assert.Equal(stored.CreatedAt, created.CreatedAt);
        Assert.True(created.LastUsedAt >= before);
        Assert.Equal("new-agent", created.UserAgent);
        Assert.Equal("203.0.113.10", created.IpAddress);
    }

    [Fact]
    public async Task Refresh_ReusedOutsideGrace_RevokesSessionAndReturnsReuseCode()
    {
        var replacedAt = time.GetUtcNow().UtcDateTime.AddSeconds(-30);
        var (stored, plaintext) = StoredToken(
            DateTime.UtcNow.AddDays(1), replacedAt, Guid.NewGuid(), replacedAt);
        AuditEntry? entry = null;
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        transaction.Setup(service => service.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Result>>>(),
                It.IsAny<Func<AuditEntry>>(),
                It.IsAny<CancellationToken>()))
            .Returns(async (
                Func<CancellationToken, Task<Result>> operation,
                Func<AuditEntry> factory,
                CancellationToken token) =>
            {
                var result = await operation(token);
                entry = factory();
                return result;
            });

        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, "agent", "203.0.113.50"), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        Assert.Equal(ErrorCodes.RefreshTokenReused, result.Code);
        refreshTokens.Verify(
            repository => repository.RevokeSessionAsync(stored.UserId, stored.SessionId, It.IsAny<CancellationToken>()),
            Times.Once);
        sessions.Verify(service => service.InvalidateSession(stored.SessionId), Times.Once);
        Assert.NotNull(entry);
        Assert.Equal(AuditAction.RefreshTokenReuseDetected, entry.Action);
        Assert.Contains(stored.SessionId.ToString("N")[..8], entry.Details!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(stored.Id.ToString("N"), entry.Details!, StringComparison.Ordinal);
        Assert.DoesNotContain(plaintext, entry.Details!);
        Assert.DoesNotContain(stored.TokenHash, entry.Details!);
        Assert.Equal("reused", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
        telemetry.Single(MetricNames.RefreshReuseDetected);
    }

    [Fact]
    public async Task Refresh_ReusedInsideGrace_RotatesFromSessionTipWithoutRevoking()
    {
        var replacedAt = time.GetUtcNow().UtcDateTime.AddSeconds(-2);
        var (presented, plaintext) = StoredToken(
            DateTime.UtcNow.AddDays(1), replacedAt, Guid.NewGuid(), replacedAt);
        var tip = TestEntities.RefreshToken(
            id: Guid.NewGuid(),
            userId: presented.UserId,
            sessionId: presented.SessionId,
            tokenHash: RefreshTokenHasher.Hash("tip-token"),
            createdAt: presented.CreatedAt,
            expiresAt: DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByHashAsync(presented.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(presented);
        refreshTokens.Setup(repository => repository.GetSessionTipAsync(presented.SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tip);
        refreshTokens.Setup(repository => repository.GetByHashAsync(tip.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tip);
        accountService.Setup(service => service.FindByIdAsync(presented.UserId)).ReturnsAsync(TestData.User());

        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(tip.ReplacedByTokenId);
        refreshTokens.Verify(
            repository => repository.RevokeSessionAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
        sessions.Verify(service => service.InvalidateSession(It.IsAny<Guid>()), Times.Never);
        transaction.VerifyNoOtherCalls();
        Assert.Equal("success", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
        Assert.Empty(telemetry.Of(MetricNames.RefreshReuseDetected));
    }

    [Fact]
    public async Task Refresh_ReuseWithGraceDisabled_RevokesSession()
    {
        var replacedAt = time.GetUtcNow().UtcDateTime.AddSeconds(-1);
        var (stored, plaintext) = StoredToken(
            DateTime.UtcNow.AddDays(1), replacedAt, Guid.NewGuid(), replacedAt);
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        transaction.Setup(service => service.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Result>>>(),
                It.IsAny<Func<AuditEntry>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        var result = await CreateHandler(graceSeconds: 0).HandleAsync(
            new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.Equal(ErrorCodes.RefreshTokenReused, result.Code);
        sessions.Verify(service => service.InvalidateSession(stored.SessionId), Times.Once);
    }

    [Fact]
    public async Task Refresh_ConcurrentRotation_FallsBackToGraceWithoutRevoking()
    {
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddDays(1));
        var rotated = TestEntities.RefreshToken(
            id: stored.Id,
            userId: stored.UserId,
            sessionId: stored.SessionId,
            tokenHash: stored.TokenHash,
            createdAt: stored.CreatedAt,
            expiresAt: stored.ExpiresAt,
            revokedAt: time.GetUtcNow().UtcDateTime,
            replacedByTokenId: Guid.NewGuid(),
            replacedAt: time.GetUtcNow().UtcDateTime);
        var tip = TestEntities.RefreshToken(
            id: rotated.ReplacedByTokenId!.Value,
            userId: stored.UserId,
            sessionId: stored.SessionId,
            tokenHash: RefreshTokenHasher.Hash("winner-tip"),
            createdAt: stored.CreatedAt,
            expiresAt: DateTime.UtcNow.AddDays(1));
        refreshTokens.SetupSequence(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored)
            .ReturnsAsync(rotated);
        refreshTokens.SetupSequence(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(false)
            .ReturnsAsync(true);
        refreshTokens.Setup(repository => repository.GetSessionTipAsync(stored.SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tip);
        refreshTokens.Setup(repository => repository.GetByHashAsync(tip.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tip);
        accountService.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        sessions.Verify(service => service.InvalidateSession(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Refresh_ExpiredToken_ReturnsUnauthorizedWithoutAudit()
    {
        var (stored, plaintext) = StoredToken(DateTime.UtcNow.AddMinutes(-1));
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        Assert.Equal(ErrorCodes.InvalidRefreshToken, result.Code);
        transaction.VerifyNoOtherCalls();
        sessions.VerifyNoOtherCalls();
        Assert.Equal("expired", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
    }

    [Fact]
    public async Task Refresh_ReuseWhenAuditUnavailable_ReturnsUnavailable()
    {
        var replacedAt = time.GetUtcNow().UtcDateTime.AddMinutes(-1);
        var (stored, plaintext) = StoredToken(
            DateTime.UtcNow.AddDays(1), replacedAt, Guid.NewGuid(), replacedAt);
        refreshTokens.Setup(repository => repository.GetByHashAsync(stored.TokenHash, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        transaction.Setup(service => service.ExecuteAsync(
                It.IsAny<Func<CancellationToken, Task<Result>>>(),
                It.IsAny<Func<AuditEntry>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failure(ErrorKind.Unavailable, "Audit unavailable.", ErrorCodes.AuditUnavailable));

        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(plaintext, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unavailable, result.Kind);
        Assert.Equal(ErrorCodes.AuditUnavailable, result.Code);
        sessions.Verify(service => service.InvalidateSession(It.IsAny<Guid>()), Times.Never);
        Assert.Equal("unavailable", telemetry.Single(MetricNames.Refresh).Tag(MetricNames.ResultTag));
        Assert.Empty(telemetry.Of(MetricNames.RefreshReuseDetected));
    }

    public void Dispose() => telemetry.Dispose();
}
