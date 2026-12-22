using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class SetRolePermissionsCommandHandler(
    IRoleService roleService,
    IPermissionService permissions,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<SetRolePermissionsCommand, RoleDto>
{
    public async Task<Result<RoleDto>> HandleAsync(SetRolePermissionsCommand command, CancellationToken cancellationToken)
    {
        var role = await roleService.FindRoleByIdAsync(command.RoleId, cancellationToken);

        if (role is null)
        {
            return Result<RoleDto>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        var requested = command.Permissions
            .Select(permission => permission.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var added = requested.Where(permission => !role.Permissions.Contains(permission)).ToList();
        var granted = added.Count;
        var revoked = role.Permissions.Where(permission => !requested.Contains(permission)).ToList();
        var removed = revoked.Count;
        var entry = new AuditEntry(
            AuditAction.RolePermissionsChanged, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent, role.Name, true);

        if (RoleRules.IsAdmin(role.Name))
        {
            var locked = Result<RoleDto>.Failure(
                ErrorKind.Conflict, "The Admin role always has every permission.", ErrorCodes.AdminRoleLocked);
            await failures.RecordAsync(locked, entry, cancellationToken);
            return locked;
        }

        var unknown = requested.Where(permission => !Permissions.IsKnown(permission)).ToList();

        if (unknown.Count > 0)
        {
            var invalid = Result<RoleDto>.Failure(
                ErrorKind.Validation, $"Unknown permission(s): {string.Join(", ", unknown)}.", ErrorCodes.UnknownPermission);
            await failures.RecordAsync(invalid, entry, cancellationToken);
            return invalid;
        }

        var actor = new PrivilegeActor(command.ActorUserId, command.ActorRoles, command.IpAddress, command.UserAgent);
        var allowed = await privilege.EnsureCanChangeRoleAsync(
            actor, [role.Name], RoleOperations.SetPermissions, cancellationToken);

        if (!allowed.IsSuccess)
        {
            return Result<RoleDto>.Failure(allowed.Kind!.Value, allowed.Error!, allowed.Code!);
        }

        var grant = await privilege.EnsureCanGrantPermanentlyAsync(
            command.ActorUserId,
            command.ActorRoles,
            added,
            null,
            command.IpAddress,
            command.UserAgent,
            string.Join(',', added),
            cancellationToken);

        if (!grant.IsSuccess)
        {
            return Result<RoleDto>.Failure(grant.Kind!.Value, grant.Error!, grant.Code!);
        }

        var owns = await privilege.EnsureOwnsAsync(
            actor, revoked, PrivilegeOperation.RemoveRolePermissions, null, cancellationToken);

        if (!owns.IsSuccess)
        {
            return Result<RoleDto>.Failure(owns.Kind!.Value, owns.Error!, owns.Code!);
        }

        IReadOnlyList<string> affected = [];

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                var changed = await ExecuteAsync(command, role, requested, token);

                if (changed.IsSuccess)
                {
                    affected = await versions.IncrementForRoleAsync(role.Id, token);
                }

                return changed;
            },
            _ => entry with { Details = $"{role.Name}: +{granted} -{removed}" },
            cancellationToken);

        if (result.IsSuccess)
        {
            permissions.Invalidate();

            foreach (var userId in affected)
            {
                sessions.InvalidateUser(userId);
            }
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<RoleDto>> ExecuteAsync(
        SetRolePermissionsCommand command,
        RoleDto role,
        IReadOnlyList<string> requested,
        CancellationToken cancellationToken)
    {
        if (await WouldLockOutAsync(command, role, requested, cancellationToken))
        {
            return Result<RoleDto>.Failure(
                ErrorKind.Conflict,
                "This change would remove your own permission to manage roles.",
                ErrorCodes.WouldLockOut);
        }

        var ordered = Permissions.All.Where(requested.Contains).ToList();

        await roleService.SetRolePermissionsAsync(role.Id, ordered, cancellationToken);

        return Result<RoleDto>.Success(role with { Permissions = ordered });
    }

    private async Task<bool> WouldLockOutAsync(
        SetRolePermissionsCommand command, RoleDto role, IReadOnlyList<string> requested, CancellationToken cancellationToken)
    {
        if (RoleRules.ContainsAdmin(command.ActorRoles) || requested.Contains(Permissions.RolesManage))
        {
            return false;
        }

        var actorHasRole = command.ActorRoles.Any(name => string.Equals(name, role.Name, StringComparison.OrdinalIgnoreCase));

        if (!actorHasRole)
        {
            return false;
        }

        var otherRoles = command.ActorRoles
            .Where(name => !string.Equals(name, role.Name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return !await permissions.HasPermissionAsync(otherRoles, Permissions.RolesManage, cancellationToken);
    }
}
