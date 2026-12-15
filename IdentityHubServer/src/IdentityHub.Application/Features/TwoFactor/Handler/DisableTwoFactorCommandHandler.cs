using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class DisableTwoFactorCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<DisableTwoFactorCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var status = await identity.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            return Result<Unit>.Failure(ErrorKind.Conflict, "Two-factor authentication is not enabled.");
        }

        var entry = TwoFactorSupport.Entry(
            AuditAction.TwoFactorDisabled, command.UserId, command.UserAgent, command.IpAddress);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        if (!await identity.CheckPasswordAsync(command.UserId, command.Password))
        {
            return Result<Unit>.Failure(ErrorKind.Validation, "Invalid password.", ErrorCodes.InvalidPassword);
        }

        if (!await identity.VerifyCodeOrRecoveryAsync(command.UserId, command.Code))
        {
            return Result<Unit>.Failure(
                ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);
        }

        if (!await identity.DisableTwoFactorAsync(command.UserId))
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "User not found.");
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);
        await refreshTokens.RevokeOtherSessionsAsync(command.UserId, command.SessionId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
