using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common.Access;

public static class AccessDecisions
{
    public const string Granted = "granted";
    public const string DeniedNoRole = "denied_no_role";
    public const string DeniedAccountDeactivated = "denied_account_deactivated";
}

public sealed record EffectivePermission(string Permission, IReadOnlyList<string> Sources, bool Implicit);

public sealed record AccessTraceStep(string Role, bool Grants);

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
        return user.Roles.Any(IsAdminRole);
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

        if (IsAdmin(user))
        {
            return snapshot.Catalog
                .Select(permission => new EffectivePermission(permission, [Roles.Admin], true))
                .ToList();
        }

        var roles = OrderedRoles(user);

        return snapshot.Catalog
            .Select(permission => new
            {
                Permission = permission,
                Sources = roles.Where(role => RoleGrants(snapshot, role, permission)).ToList()
            })
            .Where(item => item.Sources.Count > 0)
            .Select(item => new EffectivePermission(item.Permission, item.Sources, false))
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
