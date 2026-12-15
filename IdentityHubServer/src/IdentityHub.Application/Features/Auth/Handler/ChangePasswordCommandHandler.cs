using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ChangePasswordCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<ChangePasswordCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        var result = string.Equals(command.CurrentPassword, command.NewPassword, StringComparison.Ordinal)
            ? Result.Failure(
                ErrorKind.Validation,
                "The new password must be different from the current one.",
                ErrorCodes.PasswordUnchanged)
            : await identity.ChangePasswordAsync(command.UserId, command.CurrentPassword, command.NewPassword);

        if (result.IsSuccess)
        {
            await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PasswordChanged, command.UserId, null, null, null, command.IpAddress, command.UserAgent,
                result.IsSuccess ? null : result.FailureDetails(), result.IsSuccess),
            cancellationToken);

        return result.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code);
    }
}
