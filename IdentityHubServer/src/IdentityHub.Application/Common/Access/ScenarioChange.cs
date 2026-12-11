namespace IdentityHub.Application.Common.Access;

public sealed record ScenarioChange(string Type, string? UserId = null, string? RoleName = null, string? Permission = null);

public static class ScenarioChangeTypes
{
    public const string AssignRole = "AssignRole";
    public const string RemoveRole = "RemoveRole";
    public const string GrantPermission = "GrantPermission";
    public const string RevokePermission = "RevokePermission";
    public const string DeleteRole = "DeleteRole";
    public const string DeactivateUser = "DeactivateUser";

    public static readonly IReadOnlyList<string> All =
        [AssignRole, RemoveRole, GrantPermission, RevokePermission, DeleteRole, DeactivateUser];

    public static bool IsKnown(string? type)
    {
        return type is not null && All.Contains(type);
    }

    public static bool RequiresUser(string type)
    {
        return type is AssignRole or RemoveRole or DeactivateUser;
    }

    public static bool RequiresRole(string type)
    {
        return type is AssignRole or RemoveRole or GrantPermission or RevokePermission or DeleteRole;
    }

    public static bool RequiresPermission(string type)
    {
        return type is GrantPermission or RevokePermission;
    }
}
