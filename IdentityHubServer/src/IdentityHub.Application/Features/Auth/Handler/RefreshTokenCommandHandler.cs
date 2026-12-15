using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RefreshTokenCommandHandler(
    IIdentityService identity,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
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

        if (user is null || !await identity.IsActiveAsync(user.Id))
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

        if (!await refreshTokens.TrySaveChangesAsync(cancellationToken))
        {
            return Result<AuthResponse>.Failure(ErrorKind.Unauthorized, "Invalid refresh token.");
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.TokenRefreshed, user.Id, user.Email, null, null,
                command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<AuthResponse>.Success(response);
    }
}
