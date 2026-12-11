using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class DisableTwoFactorCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<DisableTwoFactorCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var status = await identity.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            return Result<Unit>.Failure(ErrorKind.Conflict, "Two-factor authentication is not enabled.");
        }

        if (!await identity.CheckPasswordAsync(command.UserId, command.Password))
        {
            await RecordAsync(command, ErrorCodes.InvalidPassword, false, cancellationToken);
            return Result<Unit>.Failure(ErrorKind.Validation, "Invalid password.", ErrorCodes.InvalidPassword);
        }

        if (!await identity.VerifyCodeOrRecoveryAsync(command.UserId, command.Code))
        {
            await RecordAsync(command, ErrorCodes.InvalidTwoFactorCode, false, cancellationToken);
            return Result<Unit>.Failure(
                ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);
        }

        if (!await identity.DisableTwoFactorAsync(command.UserId))
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "User not found.");
        }

        await refreshTokens.RevokeOtherSessionsAsync(command.UserId, command.SessionId, cancellationToken);
        await RecordAsync(command, null, true, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }

    private Task RecordAsync(DisableTwoFactorCommand command, string? details, bool succeeded, CancellationToken cancellationToken)
    {
        return audit.RecordTwoFactorAsync(
            AuditAction.TwoFactorDisabled, command.UserId, command.UserAgent, command.IpAddress, details, succeeded, cancellationToken);
    }
}
