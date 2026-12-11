using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Domain.Entities;
using Moq;

namespace IdentityHub.Tests;

public class LoginCommandHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/131.0.0.0 Safari/537.36";
    private const string IpAddress = "203.0.113.10";

    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();

    private LoginCommandHandler CreateHandler()
    {
        var issuer = new AuthTokenIssuer(TestData.TokenService().Object, refreshTokens.Object);
        return new LoginCommandHandler(identity.Object, issuer, refreshTokens.Object);
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        identity.Setup(service => service.FindByEmailAsync("test@identityhub.dev"))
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
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "wrong")).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "wrong", UserAgent, IpAddress), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokensAndPersistsRefreshToken()
    {
        var user = TestData.User();
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        identity.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("access-token", result.Value!.AccessToken);
        Assert.Equal("new-refresh-token", result.Value.RefreshToken);
        refreshTokens.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Once);
        refreshTokens.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_WithDeactivatedAccount_ReturnsForbiddenWithCode()
    {
        var user = TestData.User();
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        identity.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(false);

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
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        identity.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);
        refreshTokens.Setup(repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
            .Callback((RefreshToken token, CancellationToken _) => created = token);

        await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1", UserAgent, IpAddress), CancellationToken.None);

        Assert.NotNull(created);
        Assert.NotEqual(Guid.Empty, created.SessionId);
        Assert.Equal(UserAgent, created.UserAgent);
        Assert.Equal(IpAddress, created.IpAddress);
    }
}
