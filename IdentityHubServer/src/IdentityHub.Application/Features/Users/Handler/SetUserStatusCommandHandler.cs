using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class SetUserStatusCommandHandler(
    IAccountService accountService,
    IPrivilegePolicy privilege,
    IRefreshTokenRepository refreshTokens,
    IApiKeyRevoker apiKeys,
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

        if (modify.IsSuccess)
        {
            modify = await privilege.EnsureCanManageUserAsync(
                new PrivilegeActor(command.CurrentUserId, command.ActorRoles, command.IpAddress, command.UserAgent),
                command.UserId,
                PrivilegeOperation.SetUserStatus,
                cancellationToken);
        }

        if (!modify.IsSuccess)
        {
            return Result<UserListItemDto>.Failure(modify.Kind!.Value, modify.Error!, modify.Code!);
        }

        var changed = await transaction.ExecuteWithEntriesAsync(
            token => ExecuteAsync(command, token),
            change =>
            [
                entry with { TargetEmail = change.User.Email },
                .. change.Revocation.ToAuditEntries(command.CurrentUserId, command.IpAddress, command.UserAgent)
            ],
            cancellationToken);
        var result = changed.IsSuccess
            ? Result<UserListItemDto>.Success(changed.Value!.User)
            : Result<UserListItemDto>.Failure(changed.Kind!.Value, changed.Error!, changed.Code!);

        if (result.IsSuccess)
        {
            apiKeys.Completed(changed.Value!.Revocation);
            sessions.InvalidateUser(command.UserId);

            if (!command.IsActive)
            {
                await oidcSessions.RevokeUserAsync(command.UserId, cancellationToken);
            }
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<StatusChange>> ExecuteAsync(SetUserStatusCommand command, CancellationToken cancellationToken)
    {
        if (!command.IsActive)
        {
            if (command.UserId == command.CurrentUserId)
            {
                return Result<StatusChange>.Failure(
                    ErrorKind.Conflict, "You cannot deactivate your own account.", ErrorCodes.SelfDeactivation);
            }

            var user = await accountService.FindByIdAsync(command.UserId);

            if (user is null)
            {
                return Result<StatusChange>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
            }

            if (user.Roles.Contains(Roles.Admin) && await accountService.CountActiveAdminsAsync(command.UserId) == 0)
            {
                return Result<StatusChange>.Failure(
                    ErrorKind.Conflict, "The last active admin cannot be deactivated.", ErrorCodes.LastAdmin);
            }
        }

        var result = await accountService.SetActiveAsync(command.UserId, command.IsActive);

        if (!result.IsSuccess)
        {
            return Result<StatusChange>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);
        var revocation = new ApiKeyRevocation(command.UserId, ApiKeyRevocationReason.UserDeactivated, 0);

        if (!command.IsActive)
        {
            await refreshTokens.RevokeAllForUserAsync(command.UserId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
            revocation = await apiKeys.RevokeForUserAsync(
                command.UserId, ApiKeyRevocationReason.UserDeactivated, cancellationToken);
        }

        return Result<StatusChange>.Success(new StatusChange(result.Value!, revocation));
    }

    private sealed record StatusChange(UserListItemDto User, ApiKeyRevocation Revocation);
}
