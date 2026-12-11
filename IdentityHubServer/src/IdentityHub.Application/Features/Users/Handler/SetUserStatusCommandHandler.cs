using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class SetUserStatusCommandHandler(
    IIdentityService identity,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<SetUserStatusCommand, UserListItemDto>
{
    public async Task<Result<UserListItemDto>> HandleAsync(SetUserStatusCommand command, CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(command, cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                command.IsActive ? AuditAction.UserActivated : AuditAction.UserDeactivated,
                command.CurrentUserId,
                null,
                command.UserId,
                result.Value?.Email,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? null : result.FailureDetails(),
                result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<UserListItemDto>> ExecuteAsync(SetUserStatusCommand command, CancellationToken cancellationToken)
    {
        if (!command.IsActive)
        {
            if (command.UserId == command.CurrentUserId)
            {
                return Result<UserListItemDto>.Failure(
                    ErrorKind.Conflict, "You cannot deactivate your own account.", ErrorCodes.SelfDeactivation);
            }

            var user = await identity.FindByIdAsync(command.UserId);

            if (user is null)
            {
                return Result<UserListItemDto>.Failure(ErrorKind.NotFound, "User not found.");
            }

            if (user.Roles.Contains(Roles.Admin) && await identity.CountActiveAdminsAsync(command.UserId) == 0)
            {
                return Result<UserListItemDto>.Failure(
                    ErrorKind.Conflict, "The last active admin cannot be deactivated.", ErrorCodes.LastAdmin);
            }
        }

        var result = await identity.SetActiveAsync(command.UserId, command.IsActive);

        if (result.IsSuccess && !command.IsActive)
        {
            await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
