using IdentityHub.Domain.Enums;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Domain.Entities;
using Moq;

namespace IdentityHub.Tests;

public class RefreshTokenCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IAuditService> audit = new();

    public RefreshTokenCommandHandlerTests()
    {
        identity.Setup(service => service.IsActiveAsync(It.IsAny<string>())).ReturnsAsync(true);
        refreshTokens.Setup(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private RefreshTokenCommandHandler CreateHandler()
    {
        var issuer = new AuthTokenIssuer(TestData.TokenService().Object, refreshTokens.Object);
        return new RefreshTokenCommandHandler(identity.Object, issuer, refreshTokens.Object, audit.Object);
    }

    private static RefreshToken StoredToken(DateTime expiresAt, DateTime? revokedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = "user-1",
        Token = "old-refresh-token",
        CreatedAt = DateTime.UtcNow.AddDays(-1),
        ExpiresAt = expiresAt,
        RevokedAt = revokedAt
    };

    [Fact]
    public async Task Refresh_WithUnknownToken_ReturnsUnauthorized()
    {
        refreshTokens.Setup(repository => repository.GetByTokenAsync("missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand("missing", null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Refresh_WithRevokedToken_ReturnsUnauthorized()
    {
        var stored = StoredToken(DateTime.UtcNow.AddDays(1), DateTime.UtcNow);
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(stored.Token, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Refresh_WithActiveToken_RotatesToken()
    {
        var stored = StoredToken(DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        identity.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(stored.Token, null, null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-refresh-token", result.Value!.RefreshToken);
        Assert.NotNull(stored.RevokedAt);
        Assert.Equal("new-refresh-token", stored.ReplacedByToken);
        audit.Verify(service => service.RecordAsync(
            It.Is<AuditEntry>(entry => entry.Action == AuditAction.TokenRefreshed && !entry.ToString().Contains("refresh-token")),
            It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Refresh_OfAnInactiveUserOrAlreadyRevokedToken_ReturnsUnauthorized(bool active, bool saved)
    {
        var stored = StoredToken(DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        refreshTokens.Setup(repository => repository.TrySaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(saved);
        identity.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());
        identity.Setup(service => service.IsActiveAsync(stored.UserId)).ReturnsAsync(active);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(stored.Token, null, null), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
        audit.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Refresh_WithActiveToken_KeepsSessionAndUpdatesLastUsedAt()
    {
        var sessionId = Guid.NewGuid();
        var stored = StoredToken(DateTime.UtcNow.AddDays(1));
        stored.SessionId = sessionId;
        stored.UserAgent = "old-agent";
        stored.IpAddress = "203.0.113.10";
        stored.LastUsedAt = DateTime.UtcNow.AddHours(-2);
        RefreshToken? created = null;
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        refreshTokens.Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback((RefreshToken token, CancellationToken _) => created = token);
        identity.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var before = DateTime.UtcNow;
        var result = await CreateHandler().HandleAsync(
            new RefreshTokenCommand(stored.Token, "new-agent", null), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(created);
        Assert.Equal(sessionId, created.SessionId);
        Assert.Equal(stored.CreatedAt, created.CreatedAt);
        Assert.True(created.LastUsedAt >= before);
        Assert.Equal("new-agent", created.UserAgent);
        Assert.Equal("203.0.113.10", created.IpAddress);
    }
}
