using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ResetPasswordCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<ResetPasswordCommand, MessageResponse>
{
    public async Task<Result<MessageResponse>> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null)
        {
            await RecordAsync(command, null, command.Email, ErrorCodes.InvalidResetToken, false, cancellationToken);
            return Result<MessageResponse>.Failure(
                ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken);
        }

        var result = await identity.ResetPasswordAsync(user.Id, command.Token, command.NewPassword);

        if (!result.IsSuccess)
        {
            await RecordAsync(
                command, user.Id, user.Email, result.Code ?? "invalid_password", false, cancellationToken);
            return Result<MessageResponse>.Failure(result.Kind!.Value, result.Error!, result.Code);
        }

        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await RecordAsync(command, user.Id, user.Email, null, true, cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse("Password reset successfully."));
    }

    private Task RecordAsync(
        ResetPasswordCommand command, string? userId, string? email, string? details, bool succeeded,
        CancellationToken cancellationToken)
    {
        return audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PasswordReset, userId, email, null, null,
                command.IpAddress, command.UserAgent, details, succeeded),
            cancellationToken);
    }
}
