using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ChangePasswordCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IApiKeyRevoker apiKeys,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IOidcSessionRevoker oidcSessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures,
    IAuthMetrics metrics)
    : ICommandHandler<ChangePasswordCommand, Unit>
{
    private const string Route = "POST /api/auth/change-password";

    public async Task<Result<Unit>> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.PasswordChanged, command.UserId, null, null, null, command.IpAddress, command.UserAgent, null, true);

        if (string.Equals(command.CurrentPassword, command.NewPassword, StringComparison.Ordinal))
        {
            var unchanged = Result<Unit>.Failure(
                ErrorKind.Validation,
                "The new password must be different from the current one.",
                ErrorCodes.PasswordUnchanged);
            await failures.RecordAsync(unchanged, entry, cancellationToken);
            return unchanged;
        }

        var verified = await identity.VerifyCurrentPasswordAsync(
            command.UserId,
            command.CurrentPassword,
            Route,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        if (!verified.IsSuccess)
        {
            var failed = Result<Unit>.Failure(verified.Kind!.Value, verified.Error!, verified.Code);
            await failures.RecordAsync(failed, entry, cancellationToken);
            return failed;
        }

        var revoked = await transaction.ExecuteWithEntriesAsync(
            token => ExecuteAsync(command, token),
            revocation => [entry, .. revocation.ToAuditEntries(command.UserId, command.IpAddress, command.UserAgent)],
            cancellationToken);
        var result = revoked.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(revoked.Kind!.Value, revoked.Error!, revoked.Code);

        if (result.IsSuccess)
        {
            apiKeys.Completed(revoked.Value!);
            sessions.InvalidateUser(command.UserId);
            metrics.PasswordChanged(PasswordChangeSource.Change);
            await oidcSessions.RevokeUserAsync(command.UserId, cancellationToken);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<ApiKeyRevocation>> ExecuteAsync(
        ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var changed = await identity.ChangePasswordAsync(command.UserId, command.CurrentPassword, command.NewPassword);

        if (!changed.IsSuccess)
        {
            return Result<ApiKeyRevocation>.Failure(changed.Kind!.Value, changed.Error!, changed.Code);
        }

        await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
        await versions.IncrementForUserAsync(command.UserId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);
        var revocation = await apiKeys.RevokeForUserAsync(
            command.UserId, ApiKeyRevocationReason.PasswordChanged, cancellationToken);

        return Result<ApiKeyRevocation>.Success(revocation);
    }
}
