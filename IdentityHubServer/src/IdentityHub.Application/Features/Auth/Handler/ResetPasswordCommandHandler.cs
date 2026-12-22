using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ResetPasswordCommandHandler(
    IAccountService accountService,
    ICredentialService credentialService,
    IRefreshTokenRepository refreshTokens,
    IApiKeyRevoker apiKeys,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IOidcSessionRevoker oidcSessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures,
    IAuthMetrics metrics)
    : ICommandHandler<ResetPasswordCommand, MessageResponse>
{
    public async Task<Result<MessageResponse>> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await accountService.FindByEmailAsync(command.Email);
        var entry = new AuditEntry(
            AuditAction.PasswordReset, user?.Id, user?.Email ?? EmailMask.Mask(command.Email), null, null,
            command.IpAddress, command.UserAgent, null, true);

        var revoked = await transaction.ExecuteWithEntriesAsync(
            token => ExecuteAsync(command, user?.Id, token),
            revocation => [entry, .. revocation.ToAuditEntries(user?.Id, command.IpAddress, command.UserAgent)],
            cancellationToken);
        var result = revoked.IsSuccess
            ? Result<MessageResponse>.Success(new MessageResponse("Password reset successfully."))
            : Result<MessageResponse>.Failure(revoked.Kind!.Value, revoked.Error!, revoked.Code!);

        if (result.IsSuccess && user is not null)
        {
            apiKeys.Completed(revoked.Value!);
            sessions.InvalidateUser(user.Id);
            metrics.PasswordChanged(PasswordChangeSource.Reset);
            await oidcSessions.RevokeUserAsync(user.Id, cancellationToken);
        }

        await failures.RecordAsync(
            result, entry with { Details = result.Code == ErrorCodes.PasswordPolicy ? ErrorCodes.InvalidPassword : null }, cancellationToken);

        return result;
    }

    private async Task<Result<ApiKeyRevocation>> ExecuteAsync(
        ResetPasswordCommand command, string? userId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return Result<ApiKeyRevocation>.Failure(
                ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken);
        }

        var reset = await credentialService.ResetPasswordAsync(userId, command.Token, command.NewPassword);

        if (!reset.IsSuccess)
        {
            return Result<ApiKeyRevocation>.Failure(reset.Kind!.Value, reset.Error!, reset.Code!);
        }

        await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        await versions.IncrementForUserAsync(userId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);
        var revocation = await apiKeys.RevokeForUserAsync(userId, ApiKeyRevocationReason.PasswordReset, cancellationToken);

        return Result<ApiKeyRevocation>.Success(revocation);
    }
}
