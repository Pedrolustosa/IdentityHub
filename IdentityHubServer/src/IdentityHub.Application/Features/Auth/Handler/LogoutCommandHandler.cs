using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;
using IdentityHub.Domain.Security;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LogoutCommandHandler(
    IRefreshTokenRepository refreshTokens, ISessionInvalidator sessions, IAuditService audit)
    : ICommandHandler<LogoutCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        var stored = string.IsNullOrWhiteSpace(command.RefreshToken)
            ? null
            : await refreshTokens.GetByHashAsync(RefreshTokenHasher.Hash(command.RefreshToken), cancellationToken);

        if (stored is null)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        await refreshTokens.RevokeSessionAsync(stored.UserId, stored.SessionId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        sessions.InvalidateSession(stored.SessionId);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.Logout, stored.UserId, null, null, null, command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
