using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Operations.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Operations.Handler;

public class RevokeAllSessionsCommandHandler(
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IOidcSessionRevoker oidcSessions,
    IAuditedTransaction transaction)
    : ICommandHandler<RevokeAllSessionsCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeAllSessionsCommand command, CancellationToken cancellationToken)
    {
        if (command is { KeepCurrentSession: true, CurrentSessionId: null })
        {
            return Result<Unit>.Failure(ErrorKind.Unauthorized, "Current session could not be identified.");
        }

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                await refreshTokens.RevokeAllAsync(command.KeepCurrentSession ? command.CurrentSessionId : null, token);
                await versions.IncrementForAllAsync(token);

                return Result<Unit>.Success(Unit.Value);
            },
            _ => new AuditEntry(
                AuditAction.AllSessionsRevoked, command.UserId, null, null, null, command.IpAddress, command.UserAgent,
                command.KeepCurrentSession ? "current session kept" : "current session included", true),
            cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateAll();
            await oidcSessions.RevokeAllUsersAsync(cancellationToken);
        }

        return result;
    }
}
