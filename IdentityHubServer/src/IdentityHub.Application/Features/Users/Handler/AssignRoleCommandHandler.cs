using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class AssignRoleCommandHandler(
    IAccountService accountService,
    IRoleService roleService,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<AssignRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(AssignRoleCommand command, CancellationToken cancellationToken)
    {
        var role = command.Role.Trim();
        var entry = new AuditEntry(
            AuditAction.RoleAssigned, command.CurrentUserId, null, command.UserId, null,
            command.IpAddress, command.UserAgent, role, true);

        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase) && !command.ActorIsAdmin)
        {
            var restricted = Result<Unit>.Failure(
                ErrorKind.Conflict, "Only admins can assign the Admin role.", ErrorCodes.AdminRoleRestricted);
            await failures.RecordAsync(restricted, entry, cancellationToken);
            return restricted;
        }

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

        var rolePermissions = await ResolveRolePermissionsAsync(role, cancellationToken);

        if (rolePermissions is null)
        {
            var missing = Result<Unit>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
            await failures.RecordAsync(missing, entry, cancellationToken);
            return missing;
        }

        var grant = await privilege.EnsureCanGrantPermanentlyAsync(
            command.CurrentUserId,
            command.ActorRoles,
            rolePermissions,
            command.UserId,
            command.IpAddress,
            command.UserAgent,
            role,
            cancellationToken);

        if (!grant.IsSuccess)
        {
            return Result<Unit>.Failure(grant.Kind!.Value, grant.Error!, grant.Code!);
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
        AssignRoleCommand command, string role, CancellationToken cancellationToken)
    {
        var result = await accountService.AddToRoleAsync(command.UserId, role);

        if (!result.IsSuccess)
        {
            return Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }

    private async Task<IReadOnlyList<string>?> ResolveRolePermissionsAsync(string role, CancellationToken cancellationToken)
    {
        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            return Permissions.All;
        }

        var roles = await roleService.ListRolesAsync(cancellationToken);
        var match = roles.FirstOrDefault(item => string.Equals(item.Name, role, StringComparison.OrdinalIgnoreCase));

        return match?.Permissions;
    }
}
