using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Role;

internal static class RoleRules
{
    public static bool IsAdmin(string? role) => string.Equals(role?.Trim(), Roles.Admin, StringComparison.OrdinalIgnoreCase);

    public static bool ContainsAdmin(IEnumerable<string> roles) => roles.Any(IsAdmin);

    public static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
