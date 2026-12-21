using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Features.Auth;

public sealed record IssuedAuthSession(AuthTokens Tokens, RefreshToken RefreshToken);

public class AuthTokenIssuer(ITokenService tokenService, IRefreshTokenRepository refreshTokens, TimeProvider timeProvider)
{
    private const int UserAgentMaxLength = 512;
    private const int IpAddressMaxLength = 64;

    public async Task<IssuedAuthSession> IssueAsync(
        UserDto user,
        Guid sessionId,
        DateTime sessionCreatedAt,
        string? userAgent,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var access = tokenService.CreateAccessToken(user, sessionId);
        var issued = tokenService.CreateRefreshToken(user.Id);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        issued.Entity.SessionId = sessionId;
        issued.Entity.CreatedAt = sessionCreatedAt;
        issued.Entity.LastUsedAt = now;
        issued.Entity.UserAgent = Truncate(userAgent, UserAgentMaxLength);
        issued.Entity.IpAddress = Truncate(ipAddress, IpAddressMaxLength);

        await refreshTokens.AddAsync(issued.Entity, cancellationToken);
        return new IssuedAuthSession(
            new AuthTokens(access.Token, issued.Plaintext, access.ExpiresAt, issued.Entity.ExpiresAt, user),
            issued.Entity);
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
