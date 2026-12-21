using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Assistant;

public sealed record AssistantCaller(string UserId, bool IsAdmin, IReadOnlySet<string> Permissions)
{
    public static AssistantCaller From(string userId, PermissionsResponse permissions) =>
        new(userId, permissions.IsAdmin, permissions.Permissions.ToHashSet(StringComparer.Ordinal));

    public bool Has(string permission) => IsAdmin || Permissions.Contains(permission);
}
