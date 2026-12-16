namespace IdentityHub.Application.Features.Assistant.Tools;

public static class UserToolFilters
{
    public const string RoleProperty =
        """ "role":{"type":"string","maxLength":256,"description":"Only users with this role name."}""";

    public const string IsActiveProperty =
        """ "isActive":{"type":"boolean","description":"true for active users, false for deactivated users."}""";

    public static string? GetRole(ToolArguments arguments) => arguments.GetString("role", 256);
}
