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
        var stored = await refreshTokens.GetByHashAsync(
            RefreshTokenHasher.Hash(command.RefreshToken), cancellationToken);

        var sessionId = stored is not null && stored.UserId == command.UserId ? stored.SessionId : command.SessionId;

        if (sessionId is { } current)
        {
            await refreshTokens.RevokeSessionAsync(command.UserId, current, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);

            sessions.InvalidateSession(current);
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.Logout, command.UserId, null, null, null, command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
