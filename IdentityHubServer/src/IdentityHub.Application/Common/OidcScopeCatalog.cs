using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common;

public static class OidcScopeCatalog
{
    public static readonly IReadOnlyList<OidcScopeDto> All =
    [
        new(OidcScopes.OpenId, "Sign-in", "Confirm your identity to the application."),
        new(OidcScopes.Profile, "Profile", "Read your name."),
        new(OidcScopes.Email, "Email", "Read your email address."),
        new(OidcScopes.Roles, "Roles", "Read the roles assigned to you."),
        new(OidcScopes.OfflineAccess, "Offline access", "Keep access while you are away, using refresh tokens.")
    ];

    public static IReadOnlyList<OidcScopeDto> Describe(IEnumerable<string> scopes)
    {
        var requested = scopes.ToHashSet(StringComparer.Ordinal);
        return All.Where(scope => requested.Contains(scope.Name)).ToList();
    }

    public static IReadOnlyList<string> Normalize(IEnumerable<string>? scopes, bool includeOpenId)
    {
        var requested = (scopes ?? []).ToHashSet(StringComparer.Ordinal);

        if (includeOpenId)
        {
            requested.Add(OidcScopes.OpenId);
        }

        return OidcScopes.All.Where(requested.Contains).ToList();
    }

    public static IReadOnlyList<string> Parse(string? scope) =>
        (scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToList();
}
