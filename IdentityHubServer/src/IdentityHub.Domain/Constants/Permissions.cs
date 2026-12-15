namespace IdentityHub.Domain.Constants;

public static class Permissions
{
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string AuditRead = "audit.read";
    public const string AuditVerify = "audit.verify";
    public const string DashboardRead = "dashboard.read";
    public const string AssistantUse = "assistant.use";
    public const string OidcClientsRead = "oidc.clients.read";
    public const string OidcClientsManage = "oidc.clients.manage";
    public const string AccessSimulate = "access.simulate";
    public const string AccessReview = "access.review";

    public static readonly IReadOnlyList<string> All =
    [
        UsersRead,
        UsersManage,
        RolesRead,
        RolesManage,
        AuditRead,
        AuditVerify,
        DashboardRead,
        AssistantUse,
        OidcClientsRead,
        OidcClientsManage,
        AccessSimulate,
        AccessReview
    ];

    public static readonly IReadOnlyList<string> Sensitive =
    [
        UsersManage,
        RolesManage,
        OidcClientsManage
    ];

    public static readonly IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> Groups = All
        .GroupBy(GetResource)
        .Select(group => new KeyValuePair<string, IReadOnlyList<string>>(group.Key, group.ToList()))
        .ToList();

    public static bool IsKnown(string? permission) => permission is not null && All.Contains(permission);

    public static bool IsSensitive(string permission) => Sensitive.Contains(permission);

    public static string GetResource(string permission)
    {
        var separator = permission.IndexOf('.');
        return separator < 0 ? permission : permission[..separator];
    }
}
