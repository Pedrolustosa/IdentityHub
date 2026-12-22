using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class DisableTwoFactorCommandHandler(
    ICredentialService credentialService,
    ITwoFactorService twoFactorService,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<DisableTwoFactorCommand, Unit>
{
    private const string Route = "POST /api/two-factor/disable";

    public async Task<Result<Unit>> HandleAsync(DisableTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var status = await twoFactorService.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            return Result<Unit>.Failure(ErrorKind.Conflict, "Two-factor authentication is not enabled.", ErrorCodes.TwoFactorNotEnabled);
        }

        var entry = TwoFactorSupport.Entry(
            AuditAction.TwoFactorDisabled, command.UserId, command.UserAgent, command.IpAddress);

        var password = await credentialService.VerifyCurrentPasswordAsync(
            command.UserId,
            command.Password,
            Route,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        if (!password.IsSuccess)
        {
            var failed = Result<Unit>.FailureFrom(password);
            await failures.RecordAsync(failed, entry, cancellationToken);
            return failed;
        }

        var code = await twoFactorService.VerifyAuthenticatorOrRecoveryAsync(
            command.UserId,
            command.Code,
            Route,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        if (!code.IsSuccess)
        {
            var failed = Result<Unit>.FailureFrom(code);
            await failures.RecordAsync(failed, entry, cancellationToken);
            return failed;
        }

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
        if (!await twoFactorService.DisableTwoFactorAsync(command.UserId))
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);
        await refreshTokens.RevokeOtherSessionsAsync(command.UserId, command.SessionId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
