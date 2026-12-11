using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Session.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Session.Handler;

public class RevokeSessionCommandHandler(IRefreshTokenRepository refreshTokens, IAuditService audit)
    : ICommandHandler<RevokeSessionCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeSessionCommand command, CancellationToken cancellationToken)
    {
        var revoked = await refreshTokens.RevokeSessionAsync(command.UserId, command.SessionId, cancellationToken);

        if (!revoked)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "Session not found.");
        }

        await refreshTokens.SaveChangesAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.SessionRevoked, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, $"session {command.SessionId}", true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
