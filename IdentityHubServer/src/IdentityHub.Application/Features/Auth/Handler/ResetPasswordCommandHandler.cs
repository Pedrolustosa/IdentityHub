using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ResetPasswordCommandHandler(IIdentityService identity, IRefreshTokenRepository refreshTokens)
    : ICommandHandler<ResetPasswordCommand, MessageResponse>
{
    public async Task<Result<MessageResponse>> HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null)
        {
            return Result<MessageResponse>.Failure(
                ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken);
        }

        var result = await identity.ResetPasswordAsync(user.Id, command.Token, command.NewPassword);

        if (!result.IsSuccess)
        {
            return Result<MessageResponse>.Failure(result.Kind!.Value, result.Error!, result.Code);
        }

        await refreshTokens.RevokeAllForUserAsync(user.Id, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse("Password reset successfully."));
    }
}
