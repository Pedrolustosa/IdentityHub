using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class RegenerateRecoveryCodesCommandHandler(
    ITwoFactorService twoFactorService,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<RegenerateRecoveryCodesCommand, RecoveryCodesResponse>
{
    private const string Route = "POST /api/two-factor/recovery-codes";

    public async Task<Result<RecoveryCodesResponse>> HandleAsync(
        RegenerateRecoveryCodesCommand command, CancellationToken cancellationToken)
    {
        var status = await twoFactorService.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            return Result<RecoveryCodesResponse>.Failure(ErrorKind.Conflict, "Two-factor authentication is not enabled.", ErrorCodes.TwoFactorNotEnabled);
        }

        var entry = TwoFactorSupport.Entry(
            AuditAction.TwoFactorRecoveryCodesRegenerated, command.UserId, command.UserAgent, command.IpAddress);

        var verified = await twoFactorService.VerifyTwoFactorCodeAsync(
            command.UserId,
            command.Code,
            Route,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        if (!verified.IsSuccess)
        {
            var invalid = Result<RecoveryCodesResponse>.FailureFrom(verified);

            await failures.RecordAsync(invalid, entry, cancellationToken);

            return invalid;
        }

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                var codes = await twoFactorService.GenerateRecoveryCodesAsync(command.UserId);

                if (codes is null)
                {
                    return Result<RecoveryCodesResponse>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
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
