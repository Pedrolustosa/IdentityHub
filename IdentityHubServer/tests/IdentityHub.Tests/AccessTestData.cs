using IdentityHub.Application.Common.Access;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Tests;

internal static class AccessTestData
{
    public const string Support = "Support";
    public const string Auditor = "Auditor";
    public const string Manager = "Manager";
    public const string Empty = "Empty";

    public static AccessRole Role(string name, params string[] permissions)
    {
        return new AccessRole(name, false, permissions.ToHashSet(StringComparer.Ordinal));
    }

    public static AccessRole SystemRole(string name)
    {
        return new AccessRole(name, true, new HashSet<string>(StringComparer.Ordinal));
    }

    public static AccessUser User(string id, params string[] roles)
    {
        return new AccessUser(id, $"Person {id}", $"{id}@example.test", true, roles.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    public static AccessUser Inactive(string id, params string[] roles)
    {
        return User(id, roles) with { IsActive = false };
    }

    public static IReadOnlyList<AccessRole> DefaultRoles()
    {
        return
        [
            SystemRole(Roles.Admin),
            SystemRole(Roles.User),
            Role(Support, Permissions.UsersRead, Permissions.AuditRead),
            Role(Auditor, Permissions.AuditRead, Permissions.DashboardRead),
            Role(Manager, Permissions.RolesRead, Permissions.RolesManage),
            Role(Empty)
        ];
    }

    public static AccessSnapshot Snapshot(params AccessUser[] users)
    {
        return new AccessSnapshot(DefaultRoles(), users);
    }
}
