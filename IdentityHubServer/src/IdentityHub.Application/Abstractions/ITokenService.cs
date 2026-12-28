using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public record AccessTokenResult(string Token, DateTime ExpiresAt);

public record ChallengeTokenPayload(string UserId, int TokenVersion);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(UserDto user, Guid sessionId);
    IssuedRefreshToken CreateRefreshToken(string userId);
    string CreateChallengeToken(string userId, int tokenVersion);
    ChallengeTokenPayload? ValidateChallengeToken(string token);
}
