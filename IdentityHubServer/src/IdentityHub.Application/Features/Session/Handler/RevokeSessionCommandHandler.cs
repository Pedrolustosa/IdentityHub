using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Session.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Session.Handler;

public class RevokeSessionCommandHandler(
    IRefreshTokenRepository refreshTokens, ISessionInvalidator sessions, IAuditedTransaction transaction)
    : ICommandHandler<RevokeSessionCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeSessionCommand command, CancellationToken cancellationToken)
    {
        var result = await transaction.ExecuteAsync(
            async token =>
            {
                if (!await refreshTokens.RevokeSessionAsync(command.UserId, command.SessionId, token))
                {
                    return Result<Unit>.Failure(ErrorKind.NotFound, "Session not found.", ErrorCodes.SessionNotFound);
                }

                await refreshTokens.SaveChangesAsync(token);

                return Result<Unit>.Success(Unit.Value);
            },
            _ => new AuditEntry(
                AuditAction.SessionRevoked, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, $"session {command.SessionId.ToShortId()}", true),
            cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateSession(command.SessionId);
        }

        return result;
    }
}
