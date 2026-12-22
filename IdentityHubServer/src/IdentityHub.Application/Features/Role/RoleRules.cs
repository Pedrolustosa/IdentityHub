using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using AccessRequestEntity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.Role;

internal static class RoleRules
{
    public static bool IsAdmin(string? role) => string.Equals(role?.Trim(), Roles.Admin, StringComparison.OrdinalIgnoreCase);

    public static bool ContainsAdmin(IEnumerable<string> roles) => roles.Any(IsAdmin);

    public static string? FindPublicRole(IRegistrationPolicy registration, string? roleName) =>
        registration.SelfAssignableRoles.FirstOrDefault(
            name => string.Equals(name, roleName, StringComparison.OrdinalIgnoreCase));

    public static string? NormalizeDescription(string? description) =>
        string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    public static Result? ValidateRequestable(bool isRequestable, int? maxGrantHours, bool canBeRequestable)
    {
        if (!isRequestable)
        {
            return null;
        }

        if (!canBeRequestable)
        {
            return Result.Failure(
                ErrorKind.Conflict, "This role cannot be requested temporarily.", ErrorCodes.RoleNotRequestable);
        }

        return maxGrantHours is null or < AccessRequestEntity.MinHours or > AccessRequestEntity.MaxHours
            ? Result.Failure(
                ErrorKind.Validation,
                $"Max hours must be between {AccessRequestEntity.MinHours} and {AccessRequestEntity.MaxHours} for a requestable role.", ErrorCodes.InvalidMaxGrantHours)
            : null;
    }

    public static int? NormalizeMaxGrantHours(bool isRequestable, int? maxGrantHours) => isRequestable ? maxGrantHours : null;
}
