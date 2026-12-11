using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common.Access;

public static class ScenarioChangeStatus
{
    public const string Applied = "Applied";
    public const string Rejected = "Rejected";
}

public sealed record ScenarioOutcome(ScenarioChange Change, string Status, string? Code);

public sealed record ScenarioResult(AccessSnapshot Snapshot, IReadOnlyList<ScenarioOutcome> Outcomes);

public static class ScenarioApplier
{
    public static ScenarioResult Apply(AccessSnapshot snapshot, IEnumerable<ScenarioChange> changes, bool actorIsAdmin)
    {
        var roles = snapshot.Roles.Values.ToDictionary(role => role.Name, StringComparer.OrdinalIgnoreCase);
        var users = snapshot.Users.Values.ToDictionary(user => user.Id, StringComparer.Ordinal);
        var outcomes = new List<ScenarioOutcome>();

        foreach (var change in changes)
        {
            var code = change.Type switch
            {
                ScenarioChangeTypes.AssignRole => AssignRole(change, roles, users, actorIsAdmin),
                ScenarioChangeTypes.RemoveRole => RemoveRole(change, roles, users, actorIsAdmin),
                ScenarioChangeTypes.GrantPermission => SetPermission(change, roles, grant: true),
                ScenarioChangeTypes.RevokePermission => SetPermission(change, roles, grant: false),
                ScenarioChangeTypes.DeleteRole => DeleteRole(change, roles, users),
                ScenarioChangeTypes.DeactivateUser => DeactivateUser(change, users),
                _ => throw new ArgumentOutOfRangeException(nameof(changes), change.Type, "Unknown change type.")
            };

            outcomes.Add(new ScenarioOutcome(
                change, code is null ? ScenarioChangeStatus.Applied : ScenarioChangeStatus.Rejected, code));
        }

        return new ScenarioResult(snapshot.With(roles.Values, users.Values), outcomes);
    }

    private static string? AssignRole(
        ScenarioChange change, Dictionary<string, AccessRole> roles, Dictionary<string, AccessUser> users, bool actorIsAdmin)
    {
        var user = FindUser(change, users);
        var role = FindRole(change, roles);

        if (user is null)
        {
            return ErrorCodes.UserNotFound;
        }

        if (role is null)
        {
            return ErrorCodes.RoleNotFound;
        }

        if (AccessEvaluator.IsAdminRole(role.Name) && !actorIsAdmin)
        {
            return ErrorCodes.AdminRoleRestricted;
        }

        var updated = new HashSet<string>(user.Roles, StringComparer.OrdinalIgnoreCase) { role.Name };
        users[user.Id] = user with { Roles = updated };

        return null;
    }

    private static string? RemoveRole(
        ScenarioChange change, Dictionary<string, AccessRole> roles, Dictionary<string, AccessUser> users, bool actorIsAdmin)
    {
        var user = FindUser(change, users);
        var role = FindRole(change, roles);

        if (user is null)
        {
            return ErrorCodes.UserNotFound;
        }

        if (role is null)
        {
            return ErrorCodes.RoleNotFound;
        }

        if (AccessEvaluator.IsAdminRole(role.Name) && !actorIsAdmin)
        {
            return ErrorCodes.AdminRoleRestricted;
        }

        var updated = new HashSet<string>(user.Roles, StringComparer.OrdinalIgnoreCase);
        updated.Remove(role.Name);
        users[user.Id] = user with { Roles = updated };

        return null;
    }

    private static string? SetPermission(ScenarioChange change, Dictionary<string, AccessRole> roles, bool grant)
    {
        var role = FindRole(change, roles);

        if (role is null)
        {
            return ErrorCodes.RoleNotFound;
        }

        if (AccessEvaluator.IsAdminRole(role.Name))
        {
            return ErrorCodes.AdminRoleLocked;
        }

        var permission = change.Permission?.Trim();

        if (!Permissions.IsKnown(permission))
        {
            return ErrorCodes.UnknownPermission;
        }

        var updated = new HashSet<string>(role.Permissions, StringComparer.Ordinal);

        if (grant)
        {
            updated.Add(permission!);
        }
        else
        {
            updated.Remove(permission!);
        }

        roles[role.Name] = role with { Permissions = updated };

        return null;
    }

    private static string? DeleteRole(
        ScenarioChange change, Dictionary<string, AccessRole> roles, Dictionary<string, AccessUser> users)
    {
        var role = FindRole(change, roles);

        if (role is null)
        {
            return ErrorCodes.RoleNotFound;
        }

        if (role.IsSystem)
        {
            return ErrorCodes.SystemRoleProtected;
        }

        if (users.Values.Any(user => user.Roles.Contains(role.Name)))
        {
            return ErrorCodes.RoleInUse;
        }

        roles.Remove(role.Name);

        return null;
    }

    private static string? DeactivateUser(ScenarioChange change, Dictionary<string, AccessUser> users)
    {
        var user = FindUser(change, users);

        if (user is null)
        {
            return ErrorCodes.UserNotFound;
        }

        users[user.Id] = user with { IsActive = false };

        return null;
    }

    private static AccessUser? FindUser(ScenarioChange change, Dictionary<string, AccessUser> users)
    {
        return change.UserId is not null && users.TryGetValue(change.UserId.Trim(), out var user) ? user : null;
    }

    private static AccessRole? FindRole(ScenarioChange change, Dictionary<string, AccessRole> roles)
    {
        return change.RoleName is not null && roles.TryGetValue(change.RoleName.Trim(), out var role) ? role : null;
    }
}
