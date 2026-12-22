using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Security;
using Moq;

namespace IdentityHub.Tests;

internal static class TestData
{
    public const string ChallengeToken = "challenge-token";

    public static UserDto User() =>
        new("user-1", "Test User", "test@identityhub.dev", "+5581999999999", ["User"]);

    public static Mock<ILoginThrottle> LoginThrottle()
    {
        var throttle = new Mock<ILoginThrottle>();
        throttle.Setup(service => service.GetBlockAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeSpan?)null);
        throttle.Setup(service => service.RecordFailureAsync(It.IsAny<LoginThrottleSubject>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LoginThrottleFailure(false, null));
        return throttle;
    }

    public static Mock<ITokenService> TokenService()
    {
        var tokens = new Mock<ITokenService>();

        tokens.Setup(service => service.CreateAccessToken(It.IsAny<UserDto>(), It.IsAny<Guid>()))
            .Returns(new AccessTokenResult("access-token", DateTime.UtcNow.AddMinutes(15)));

        tokens.Setup(service => service.CreateRefreshToken(It.IsAny<string>()))
            .Returns((string userId) =>
            {
                const string plaintext = "new-refresh-token";
                return new IssuedRefreshToken(
                    new RefreshToken
                    {
                        Id = Guid.NewGuid(),
                        UserId = userId,
                        TokenHash = RefreshTokenHasher.Hash(plaintext),
                        CreatedAt = DateTime.UtcNow,
                        ExpiresAt = DateTime.UtcNow.AddDays(7)
                    },
                    plaintext);
            });

        tokens.Setup(service => service.CreateChallengeToken(It.IsAny<string>())).Returns(ChallengeToken);
        tokens.Setup(service => service.ValidateChallengeToken(ChallengeToken)).Returns("user-1");

        return tokens;
    }
}
