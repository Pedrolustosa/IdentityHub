using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ChangePasswordCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<ChangePasswordCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.PasswordChanged, command.UserId, null, null, null, command.IpAddress, command.UserAgent, null, true);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        if (string.Equals(command.CurrentPassword, command.NewPassword, StringComparison.Ordinal))
        {
            return Result<Unit>.Failure(
                ErrorKind.Validation,
                "The new password must be different from the current one.",
                ErrorCodes.PasswordUnchanged);
        }

        var changed = await identity.ChangePasswordAsync(command.UserId, command.CurrentPassword, command.NewPassword);

        if (!changed.IsSuccess)
        {
            return Result<Unit>.Failure(changed.Kind!.Value, changed.Error!, changed.Code);
        }

        await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
        await versions.IncrementForUserAsync(command.UserId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
