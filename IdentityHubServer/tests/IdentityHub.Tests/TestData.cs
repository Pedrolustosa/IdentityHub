using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using Moq;

namespace IdentityHub.Tests;

internal static class TestData
{
    public static UserDto User() =>
        new("user-1", "Test User", "test@identityhub.dev", "+5581999999999", ["User"]);

    public static Mock<ITokenService> TokenService()
    {
        var tokens = new Mock<ITokenService>();

        tokens.Setup(service => service.CreateAccessToken(It.IsAny<UserDto>(), It.IsAny<Guid>()))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));

        tokens.Setup(service => service.CreateRefreshToken(It.IsAny<string>()))
            .Returns((string userId) => new RefreshToken
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Token = "new-refresh-token",
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(7)
            });

        return tokens;
    }
}
