using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class RegenerateRecoveryCodesCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<RegenerateRecoveryCodesCommand, RecoveryCodesResponse>
{
    public async Task<Result<RecoveryCodesResponse>> HandleAsync(
        RegenerateRecoveryCodesCommand command, CancellationToken cancellationToken)
    {
        var status = await identity.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            return Result<RecoveryCodesResponse>.Failure(ErrorKind.Conflict, "Two-factor authentication is not enabled.");
        }

        if (!await identity.VerifyAuthenticatorCodeAsync(command.UserId, command.Code))
        {
            await RecordAsync(command, ErrorCodes.InvalidTwoFactorCode, false, cancellationToken);
            return Result<RecoveryCodesResponse>.Failure(
                ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);
        }

        var codes = await identity.GenerateRecoveryCodesAsync(command.UserId);

        if (codes is null)
        {
            return Result<RecoveryCodesResponse>.Failure(ErrorKind.NotFound, "User not found.");
        }

        await refreshTokens.RevokeOtherSessionsAsync(command.UserId, command.SessionId, cancellationToken);
        await RecordAsync(command, null, true, cancellationToken);

        return Result<RecoveryCodesResponse>.Success(new RecoveryCodesResponse(codes));
    }

    private Task RecordAsync(
        RegenerateRecoveryCodesCommand command, string? details, bool succeeded, CancellationToken cancellationToken)
    {
        return audit.RecordTwoFactorAsync(
            AuditAction.TwoFactorRecoveryCodesRegenerated, command.UserId, command.UserAgent, command.IpAddress,
            details, succeeded, cancellationToken);
    }
}
