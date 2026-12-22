using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class RemoveRoleCommandHandler(
    IAccountService accountService,
    IPermissionService permissions,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<RemoveRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveRoleCommand command, CancellationToken cancellationToken)
    {
        var role = command.Role.Trim();
        var entry = new AuditEntry(
            AuditAction.RoleRemoved, command.CurrentUserId, null, command.UserId, null,
            command.IpAddress, command.UserAgent, role, true);

        var modify = await privilege.EnsureCanModifyUserAsync(
            command.CurrentUserId,
            command.ActorRoles,
            command.UserId,
            command.IpAddress,
            command.UserAgent,
            role,
            cancellationToken);

        if (!modify.IsSuccess)
        {
            return Result<Unit>.Failure(modify.Kind!.Value, modify.Error!, modify.Code!);
        }

        if (!string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            var owns = await privilege.EnsureOwnsAsync(
                new PrivilegeActor(command.CurrentUserId, command.ActorRoles, command.IpAddress, command.UserAgent),
                await permissions.GetPermissionsAsync([role], cancellationToken),
                PrivilegeOperation.RemoveUserRole,
                command.UserId,
                cancellationToken);

            if (!owns.IsSuccess)
            {
                return Result<Unit>.Failure(owns.Kind!.Value, owns.Error!, owns.Code!);
            }
        }

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, role, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(
        RemoveRoleCommand command, string role, CancellationToken cancellationToken)
    {
        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            if (!command.ActorIsAdmin)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "Only admins can remove the Admin role.", ErrorCodes.AdminRoleRestricted);
            }

            if (command.UserId == command.CurrentUserId)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "You cannot remove your own Admin role.", ErrorCodes.SelfRoleRemoval);
            }

            var user = await accountService.FindByIdAsync(command.UserId);

            if (user is not null
                && user.Roles.Contains(Roles.Admin)
                && await accountService.CountActiveAdminsAsync(command.UserId) == 0)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "The Admin role cannot be removed from the last active admin.", ErrorCodes.LastAdmin);
            }
        }

        var result = await accountService.RemoveFromRoleAsync(command.UserId, role);

        if (!result.IsSuccess)
        {
            return Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
