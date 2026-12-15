using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class RegenerateRecoveryCodesCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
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

        var entry = TwoFactorSupport.Entry(
            AuditAction.TwoFactorRecoveryCodesRegenerated, command.UserId, command.UserAgent, command.IpAddress);

        if (!await identity.VerifyAuthenticatorCodeAsync(command.UserId, command.Code))
        {
            var invalid = Result<RecoveryCodesResponse>.Failure(
                ErrorKind.Validation, "Invalid verification code.", ErrorCodes.InvalidTwoFactorCode);

            await failures.RecordAsync(invalid, entry, cancellationToken);

            return invalid;
        }

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                var codes = await identity.GenerateRecoveryCodesAsync(command.UserId);

                if (codes is null)
                {
                    return Result<RecoveryCodesResponse>.Failure(ErrorKind.NotFound, "User not found.");
                }

                await versions.IncrementForUserAsync(command.UserId, token);
                await refreshTokens.RevokeOtherSessionsAsync(command.UserId, command.SessionId, token);

                return Result<RecoveryCodesResponse>.Success(new RecoveryCodesResponse(codes));
            },
            _ => entry,
            cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);
        }

        return result;
    }
}
