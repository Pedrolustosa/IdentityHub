using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public static class UserToolFilters
{
    public const string RoleProperty = """ "role":{"type":"string","enum":["Admin","User"],"description":"Only users with this role."}""";
    public const string IsActiveProperty = """ "isActive":{"type":"boolean","description":"true for active users, false for deactivated users."}""";

    public static string? GetRole(ToolArguments arguments)
    {
        return arguments.GetChoice("role", Roles.All);
    }
}
