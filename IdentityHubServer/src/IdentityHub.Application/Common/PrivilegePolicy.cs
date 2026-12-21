using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Common;

public class PrivilegePolicy(
    IPermissionService permissionService, IIdentityService identity, IAuditService audit, ISecurityMetrics metrics)
    : IPrivilegePolicy
{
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
        var target = await identity.FindByIdAsync(targetUserId);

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

    private static List<string> Normalize(IEnumerable<string> permissions) =>
        permissions
            .Where(permission => !string.IsNullOrWhiteSpace(permission))
            .Select(permission => permission.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
