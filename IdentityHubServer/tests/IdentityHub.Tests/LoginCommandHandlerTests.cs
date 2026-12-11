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
            new LoginCommand("test@identityhub.dev", "Password1"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var user = TestData.User();
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "wrong")).ReturnsAsync(false);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "wrong"), CancellationToken.None);

        Assert.Equal(ErrorKind.Unauthorized, result.Kind);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokensAndPersistsRefreshToken()
    {
        var user = TestData.User();
        identity.Setup(service => service.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        identity.Setup(service => service.CheckPasswordAsync(user.Id, "Password1")).ReturnsAsync(true);
        identity.Setup(service => service.IsActiveAsync(user.Id)).ReturnsAsync(true);

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1"), CancellationToken.None);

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

        var result = await CreateHandler().HandleAsync(new LoginCommand(user.Email, "Password1"), CancellationToken.None);

        Assert.Equal(ErrorKind.Forbidden, result.Kind);
        Assert.Equal(ErrorCodes.AccountDeactivated, result.Code);
        refreshTokens.Verify(
            repository => repository.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
