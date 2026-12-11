using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Auth;

public class AuthTokenIssuer(ITokenService tokenService, IRefreshTokenRepository refreshTokens)
{
    public async Task<AuthResponse> IssueAsync(UserDto user, CancellationToken cancellationToken)
    {
        var access = tokenService.CreateAccessToken(user);
        var refresh = tokenService.CreateRefreshToken(user.Id);
        await refreshTokens.AddAsync(refresh, cancellationToken);
        return new AuthResponse(access.Token, refresh.Token, access.ExpiresAt, user);
    }
}
