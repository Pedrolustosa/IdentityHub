using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class SetUserStatusCommandHandler(
    IIdentityService identity,
    IPrivilegePolicy privilege,
    IRefreshTokenRepository refreshTokens,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IOidcSessionRevoker oidcSessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<SetUserStatusCommand, UserListItemDto>
{
    public async Task<Result<UserListItemDto>> HandleAsync(SetUserStatusCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            command.IsActive ? AuditAction.UserActivated : AuditAction.UserDeactivated,
            command.CurrentUserId, null, command.UserId, null, command.IpAddress, command.UserAgent, null, true);

        var modify = await privilege.EnsureCanModifyUserAsync(
            command.CurrentUserId,
            command.ActorRoles,
            command.UserId,
            command.IpAddress,
            command.UserAgent,
            command.IsActive ? "activate" : "deactivate",
            cancellationToken);

        if (!modify.IsSuccess)
        {
            return Result<UserListItemDto>.Failure(modify.Kind!.Value, modify.Error!, modify.Code);
        }

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, token), user => entry with { TargetEmail = user.Email }, cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);

            if (!command.IsActive)
            {
                await oidcSessions.RevokeUserAsync(command.UserId, cancellationToken);
            }
        }

        await failures.RecordAsync(result, entry, cancellationToken);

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

        if (!result.IsSuccess)
        {
            return result;
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);

        if (!command.IsActive)
        {
            await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
