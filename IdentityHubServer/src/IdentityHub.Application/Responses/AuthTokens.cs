using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record AuthTokens(
    string AccessToken, string RefreshToken, DateTime ExpiresAt, DateTime RefreshTokenExpiresAt, UserDto User);
