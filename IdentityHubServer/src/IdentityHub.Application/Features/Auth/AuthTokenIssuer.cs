using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Auth;

public class AuthTokenIssuer(ITokenService tokenService, IRefreshTokenRepository refreshTokens)
{
    private const int UserAgentMaxLength = 512;
    private const int IpAddressMaxLength = 64;

    public async Task<AuthResponse> IssueAsync(
        UserDto user,
        Guid sessionId,
        DateTime sessionCreatedAt,
        string? userAgent,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var access = tokenService.CreateAccessToken(user, sessionId);
        var refresh = tokenService.CreateRefreshToken(user.Id);

        refresh.SessionId = sessionId;
        refresh.CreatedAt = sessionCreatedAt;
        refresh.LastUsedAt = DateTime.UtcNow;
        refresh.UserAgent = Truncate(userAgent, UserAgentMaxLength);
        refresh.IpAddress = Truncate(ipAddress, IpAddressMaxLength);

        await refreshTokens.AddAsync(refresh, cancellationToken);
        return new AuthResponse(access.Token, refresh.Token, access.ExpiresAt, user);
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
