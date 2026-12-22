using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Common;

public class PrivilegePolicy(
    IPermissionService permissionService,
    IAccountService accountService,
    IRegistrationPolicy registration,
    IAuditService audit,
    ISecurityMetrics metrics)
    : IPrivilegePolicy
{
    public static string Label(PrivilegeOperation operation) => operation switch
    {
        PrivilegeOperation.GrantPermissions => "role.grant_permissions",
        PrivilegeOperation.ModifyAdminAccount => "user.modify_admin",
        PrivilegeOperation.ApproveAccessRequest => "access_request.approve",
        PrivilegeOperation.SetUserStatus => "user.set_status",
        PrivilegeOperation.RemoveUserRole => "user.remove_role",
        PrivilegeOperation.RemoveRolePermissions => "role.remove_permissions",
        PrivilegeOperation.MakeRoleRequestable => "role.make_requestable",
        PrivilegeOperation.DeleteRole => "role.delete",
        PrivilegeOperation.ChangePublicRole => "role.change_public",
        PrivilegeOperation.ResetTwoFactor => "user.reset_two_factor",
        _ => "unknown"
    };

    public bool IsPublicRole(string? roleName) => RoleRules.FindPublicRole(registration, roleName) is not null;

    public async Task<bool> CanGrantAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        IEnumerable<string> permissions,
        PrivilegePossession possession,
        CancellationToken cancellationToken = default)
    {
        var required = Normalize(permissions);

        if (required.Count == 0)
        {
            return true;
        }

        if (possession == PrivilegePossession.Effective)
        {
            var effective = await permissionService.GetUserPermissionsAsync(actorUserId, actorRoles, cancellationToken);

            return effective.IsAdmin || required.All(permission => effective.Permissions.Contains(permission));
        }

        var roles = actorRoles.ToList();

        if (RoleRules.ContainsAdmin(roles))
        {
            return true;
        }

        var owned = await permissionService.GetPermissionsAsync(roles, cancellationToken);
        var ownedSet = owned.ToHashSet(StringComparer.Ordinal);

        return required.All(ownedSet.Contains);
    }

    public async Task<bool> CanModifyUserAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        string targetUserId,
        CancellationToken cancellationToken = default)
    {
        var target = await accountService.FindByIdAsync(targetUserId);

        if (target is null || !RoleRules.ContainsAdmin(target.Roles))
        {
            return true;
        }

        return RoleRules.ContainsAdmin(actorRoles);
    }

    public async Task<Result> EnsureCanGrantPermanentlyAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        IEnumerable<string> permissions,
        string? targetUserId,
        string? ipAddress,
        string? userAgent,
        string? details,
        CancellationToken cancellationToken = default)
    {
        var required = Normalize(permissions);

        if (await CanGrantAsync(actorUserId, actorRoles, required, PrivilegePossession.PermanentRoles, cancellationToken))
        {
            return Result.Success();
        }

        metrics.PrivilegeEscalationBlocked(PrivilegeOperation.GrantPermissions);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PrivilegeEscalationBlocked,
                actorUserId,
                null,
                targetUserId,
                null,
                ipAddress,
                userAgent,
                details ?? string.Join(',', required),
                false),
            cancellationToken);

        return Result.Failure(
            ErrorKind.Forbidden,
            "You cannot grant permissions you do not have.",
            ErrorCodes.PrivilegeEscalation);
    }

    public async Task<Result> EnsureCanModifyUserAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        string targetUserId,
        string? ipAddress,
        string? userAgent,
        string? details,
        CancellationToken cancellationToken = default)
    {
        if (await CanModifyUserAsync(actorUserId, actorRoles, targetUserId, cancellationToken))
        {
            return Result.Success();
        }

        metrics.PrivilegeEscalationBlocked(PrivilegeOperation.ModifyAdminAccount);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.AdminAccountProtected,
                actorUserId,
                null,
                targetUserId,
                null,
                ipAddress,
                userAgent,
                details,
                false),
            cancellationToken);

        return Result.Failure(
            ErrorKind.Forbidden,
            "Only admins can modify admin accounts.",
            ErrorCodes.AdminAccountRestricted);
    }

    public async Task<Result> EnsureOwnsAsync(
        PrivilegeActor actor,
        IEnumerable<string> permissions,
        PrivilegeOperation operation,
        string? targetUserId,
        CancellationToken cancellationToken = default)
    {
        var required = Normalize(permissions);

        if (required.Count == 0 || RoleRules.ContainsAdmin(actor.Roles))
        {
            return Result.Success();
        }

        var owned = (await permissionService.GetPermissionsAsync(actor.Roles, cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var missing = required.Where(permission => !owned.Contains(permission)).ToList();

        if (missing.Count == 0)
        {
            return Result.Success();
        }

        metrics.PrivilegeEscalationBlocked(operation);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PrivilegeEscalationBlocked,
                actor.UserId,
                null,
                targetUserId,
                null,
                actor.IpAddress,
                actor.UserAgent,
                $"operation {Label(operation)}; missing {string.Join(',', missing)}",
                false),
            cancellationToken);

        return Result.Failure(
            ErrorKind.Forbidden,
            operation == PrivilegeOperation.ApproveAccessRequest
                ? "You can only approve access to permissions you hold permanently."
                : "You can only manage access you hold permanently.",
            ErrorCodes.PrivilegeEscalation);
    }

    public async Task<Result> EnsureCanManageUserAsync(
        PrivilegeActor actor,
        string targetUserId,
        PrivilegeOperation operation,
        CancellationToken cancellationToken = default)
    {
        if (RoleRules.ContainsAdmin(actor.Roles))
        {
            return Result.Success();
        }

        var target = await accountService.FindByIdAsync(targetUserId);

        if (target is null)
        {
            return Result.Success();
        }

        var held = await permissionService.GetPermissionsAsync(target.Roles, cancellationToken);

        return await EnsureOwnsAsync(actor, held, operation, targetUserId, cancellationToken);
    }

    public async Task<Result> EnsureCanChangeRoleAsync(
        PrivilegeActor actor,
        IEnumerable<string> roleNames,
        string operation,
        CancellationToken cancellationToken = default)
    {
        if (RoleRules.ContainsAdmin(actor.Roles))
        {
            return Result.Success();
        }

        var role = roleNames.Select(name => RoleRules.FindPublicRole(registration, name)).FirstOrDefault(name => name is not null);

        if (role is null)
        {
            return Result.Success();
        }

        metrics.PrivilegeEscalationBlocked(PrivilegeOperation.ChangePublicRole);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PublicRoleProtected,
                actor.UserId,
                null,
                null,
                null,
                actor.IpAddress,
                actor.UserAgent,
                $"role {role}; operation {operation}",
                false),
            cancellationToken);

        return Result.Failure(
            ErrorKind.Forbidden,
            "Only admins can change a role that is assigned at registration.",
            ErrorCodes.PublicRoleRestricted);
    }

    private static List<string> Normalize(IEnumerable<string> permissions) =>
        permissions
            .Where(permission => !string.IsNullOrWhiteSpace(permission))
            .Select(permission => permission.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
