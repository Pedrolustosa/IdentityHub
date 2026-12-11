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

    private RefreshTokenCommandHandler CreateHandler()
    {
        var issuer = new AuthTokenIssuer(TestData.TokenService().Object, refreshTokens.Object);
        return new RefreshTokenCommandHandler(identity.Object, issuer, refreshTokens.Object);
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

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand("missing"), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Refresh_WithRevokedToken_ReturnsUnauthorized()
    {
        var stored = StoredToken(DateTime.UtcNow.AddDays(1), DateTime.UtcNow);
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(stored.Token), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Refresh_WithActiveToken_RotatesToken()
    {
        var stored = StoredToken(DateTime.UtcNow.AddDays(1));
        refreshTokens.Setup(repository => repository.GetByTokenAsync(stored.Token, It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        identity.Setup(service => service.FindByIdAsync(stored.UserId)).ReturnsAsync(TestData.User());

        var result = await CreateHandler().HandleAsync(new RefreshTokenCommand(stored.Token), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("new-refresh-token", result.Value!.RefreshToken);
        Assert.NotNull(stored.RevokedAt);
        Assert.Equal("new-refresh-token", stored.ReplacedByToken);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
