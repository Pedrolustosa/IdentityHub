using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Abstractions;

public record AccessTokenResult(string Token, DateTime ExpiresAt);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(UserDto user, Guid sessionId);
    RefreshToken CreateRefreshToken(string userId);
    string CreateChallengeToken(string userId);
    string? ValidateChallengeToken(string token);
}
