using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RefreshTokenCommandHandler(
    IIdentityService identity,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens)
    : ICommandHandler<RefreshTokenCommand, AuthResponse>
{
    public async Task<Result<AuthResponse>> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken)
    {
        var stored = await refreshTokens.GetByTokenAsync(command.RefreshToken, cancellationToken);

        if (stored is null || !stored.IsActive)
        {
            return Result<AuthResponse>.Failure(ErrorKind.Unauthorized, "Invalid refresh token.");
        }

        var user = await identity.FindByIdAsync(stored.UserId);

        if (user is null)
        {
            return Result<AuthResponse>.Failure(ErrorKind.Unauthorized, "Invalid refresh token.");
        }

        var response = await tokenIssuer.IssueAsync(
            user,
            stored.SessionId,
            stored.CreatedAt,
            string.IsNullOrWhiteSpace(command.UserAgent) ? stored.UserAgent : command.UserAgent,
            string.IsNullOrWhiteSpace(command.IpAddress) ? stored.IpAddress : command.IpAddress,
            cancellationToken);
        stored.Revoke(response.RefreshToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<AuthResponse>.Success(response);
    }
}
