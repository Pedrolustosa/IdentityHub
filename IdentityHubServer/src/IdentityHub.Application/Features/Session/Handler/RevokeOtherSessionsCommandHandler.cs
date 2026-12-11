using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Session.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Session.Handler;

public class RevokeOtherSessionsCommandHandler(IRefreshTokenRepository refreshTokens, IAuditService audit)
    : ICommandHandler<RevokeOtherSessionsCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeOtherSessionsCommand command, CancellationToken cancellationToken)
    {
        if (command.CurrentSessionId is not { } currentSessionId || currentSessionId == Guid.Empty)
        {
            return Result<Unit>.Failure(ErrorKind.Unauthorized, "Current session could not be identified.");
        }

        await refreshTokens.RevokeOtherSessionsAsync(command.UserId, currentSessionId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OtherSessionsRevoked, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
