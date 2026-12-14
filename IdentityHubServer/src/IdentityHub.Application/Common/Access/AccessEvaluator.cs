using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common.Access;

public static class AccessDecisions
{
    public const string Granted = "granted";
    public const string DeniedNoRole = "denied_no_role";
    public const string DeniedAccountDeactivated = "denied_account_deactivated";
}

public sealed record EffectivePermission(
    string Permission,
    IReadOnlyList<string> Sources,
    bool Implicit,
    IReadOnlyList<AccessTemporaryGrant>? Temporary = null)
{
    public IReadOnlyList<AccessTemporaryGrant> TemporarySources => Temporary ?? [];
}

public sealed record AccessTraceStep(string Role, bool Grants, bool Temporary = false, DateTime? ExpiresAt = null);

public sealed record AccessCheckResult(
    bool Allowed, string Decision, IReadOnlyList<AccessTraceStep> Trace, IReadOnlyList<string> GrantableBy);

public sealed record UserImpact(
    string UserId,
    IReadOnlyList<string> RolesBefore,
    IReadOnlyList<string> RolesAfter,
    IReadOnlyList<string> Gained,
    IReadOnlyList<string> Lost);

public static class AccessEvaluator
{
    public static bool IsAdmin(AccessUser user)
    {
        return user.Roles.Any(IsAdminRole) || user.Grants.Any(grant => IsAdminRole(grant.Role));
    }

    public static IReadOnlyList<AccessTemporaryGrant> OrderedGrants(AccessUser user)
    {
        return user.Grants
            .OrderBy(grant => grant.Role, StringComparer.OrdinalIgnoreCase)
            .ThenBy(grant => grant.ExpiresAt)
            .ToList();
    }

    public static bool IsAdminRole(string role)
    {
        return string.Equals(role.Trim(), Roles.Admin, StringComparison.OrdinalIgnoreCase);
    }

    public static bool RoleGrants(AccessSnapshot snapshot, string roleName, string permission)
    {
        if (!snapshot.Catalog.Contains(permission))
        {
            return false;
        }

        if (IsAdminRole(roleName))
        {
            return true;
        }

        return snapshot.FindRole(roleName)?.Permissions.Contains(permission) == true;
    }

    public static IReadOnlyList<string> OrderedRoles(AccessUser user)
    {
        return user.Roles.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<EffectivePermission> Effective(AccessSnapshot snapshot, AccessUser user)
    {
        if (!user.IsActive)
        {
            return [];
        }

        var grants = OrderedGrants(user);

        if (IsAdmin(user))
        {
            IReadOnlyList<AccessTemporaryGrant> adminGrants = user.Roles.Any(IsAdminRole)
                ? []
                : grants.Where(grant => IsAdminRole(grant.Role)).ToList();
            IReadOnlyList<string> adminSources = adminGrants.Count == 0 ? [Roles.Admin] : [];

            return snapshot.Catalog
                .Select(permission => new EffectivePermission(permission, adminSources, true, adminGrants))
                .ToList();
        }

        var roles = OrderedRoles(user);

        return snapshot.Catalog
            .Select(permission => new
            {
                Permission = permission,
                Sources = roles.Where(role => RoleGrants(snapshot, role, permission)).ToList(),
                Temporary = grants.Where(grant => RoleGrants(snapshot, grant.Role, permission)).ToList()
            })
            .Where(item => item.Sources.Count > 0 || item.Temporary.Count > 0)
            .Select(item => new EffectivePermission(item.Permission, item.Sources, false, item.Temporary))
            .ToList();
    }

    public static IReadOnlySet<string> EffectiveSet(AccessSnapshot snapshot, AccessUser user)
    {
        return Effective(snapshot, user).Select(item => item.Permission).ToHashSet(StringComparer.Ordinal);
    }

    public static AccessCheckResult Check(AccessSnapshot snapshot, AccessUser user, string permission)
    {
        var trace = OrderedRoles(user)
            .Select(role => new AccessTraceStep(role, RoleGrants(snapshot, role, permission)))
            .Concat(OrderedGrants(user)
                .Select(grant => new AccessTraceStep(grant.Role, RoleGrants(snapshot, grant.Role, permission), true, grant.ExpiresAt)))
            .ToList();

        if (!user.IsActive)
        {
            return new AccessCheckResult(false, AccessDecisions.DeniedAccountDeactivated, trace, []);
        }

        if (trace.Any(step => step.Grants))
        {
            return new AccessCheckResult(true, AccessDecisions.Granted, trace, []);
        }

        var grantableBy = snapshot.Roles.Values
            .Where(role => RoleGrants(snapshot, role.Name, permission))
            .OrderBy(role => IsAdminRole(role.Name))
            .ThenBy(role => role.Name, StringComparer.OrdinalIgnoreCase)
            .Select(role => role.Name)
            .ToList();

        return new AccessCheckResult(false, AccessDecisions.DeniedNoRole, trace, grantableBy);
    }

    public static IReadOnlyList<UserImpact> Diff(AccessSnapshot before, AccessSnapshot after)
    {
        var impacts = new List<UserImpact>();

        foreach (var previous in before.Users.Values)
        {
            var current = after.FindUser(previous.Id);

            if (current is null)
            {
                continue;
            }

            var beforeSet = EffectiveSet(before, previous);
            var afterSet = EffectiveSet(after, current);
            var gained = after.Catalog.Where(permission => afterSet.Contains(permission) && !beforeSet.Contains(permission)).ToList();
            var lost = before.Catalog.Where(permission => beforeSet.Contains(permission) && !afterSet.Contains(permission)).ToList();

            if (gained.Count == 0 && lost.Count == 0)
            {
                continue;
            }

            impacts.Add(new UserImpact(previous.Id, OrderedRoles(previous), OrderedRoles(current), gained, lost));
        }

        return impacts;
    }
}
