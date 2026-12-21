using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ResetPasswordCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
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
        var user = await identity.FindByEmailAsync(command.Email);
        var entry = new AuditEntry(
            AuditAction.PasswordReset, user?.Id, user?.Email ?? command.Email, null, null,
            command.IpAddress, command.UserAgent, null, true);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, user?.Id, token), _ => entry, cancellationToken);

        if (result.IsSuccess && user is not null)
        {
            sessions.InvalidateUser(user.Id);
            metrics.PasswordChanged(PasswordChangeSource.Reset);
            await oidcSessions.RevokeUserAsync(user.Id, cancellationToken);
        }

        await failures.RecordAsync(
            result, entry with { Details = result.Code is null ? ErrorCodes.InvalidPassword : null }, cancellationToken);

        return result;
    }

    private async Task<Result<MessageResponse>> ExecuteAsync(
        ResetPasswordCommand command, string? userId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return Result<MessageResponse>.Failure(
                ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken);
        }

        var reset = await identity.ResetPasswordAsync(userId, command.Token, command.NewPassword);

        if (!reset.IsSuccess)
        {
            return Result<MessageResponse>.Failure(reset.Kind!.Value, reset.Error!, reset.Code);
        }

        await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        await versions.IncrementForUserAsync(userId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse("Password reset successfully."));
    }
}
