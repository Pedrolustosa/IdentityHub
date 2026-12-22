using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Operations.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Operations.Handler;

public class RevokeAllSessionsCommandHandler(
    IRefreshTokenRepository refreshTokens,
    IApiKeyRevoker apiKeys,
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
            return Result<Unit>.Failure(ErrorKind.Unauthorized, "Current session could not be identified.", ErrorCodes.SessionNotIdentified);
        }

        var revoked = await transaction.ExecuteWithEntriesAsync(
            async token =>
            {
                await refreshTokens.RevokeAllAsync(command.KeepCurrentSession ? command.CurrentSessionId : null, token);
                await versions.IncrementForAllAsync(token);
                var revocation = await apiKeys.RevokeAllAsync(ApiKeyRevocationReason.AllSessionsRevoked, token);

                return Result<ApiKeyRevocation>.Success(revocation);
            },
            revocation =>
            [
                new AuditEntry(
                    AuditAction.AllSessionsRevoked, command.UserId, null, null, null, command.IpAddress, command.UserAgent,
                    command.KeepCurrentSession ? "current session kept" : "current session included", true),
                .. revocation.ToAuditEntries(command.UserId, command.IpAddress, command.UserAgent)
            ],
            cancellationToken);
        var result = revoked.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(revoked.Kind!.Value, revoked.Error!, revoked.Code!);

        if (result.IsSuccess)
        {
            apiKeys.Completed(revoked.Value!);
            sessions.InvalidateAll();
            await oidcSessions.RevokeAllUsersAsync(cancellationToken);
        }

        return result;
    }
}
