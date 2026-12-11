namespace IdentityHub.Domain.Constants;

public static class OidcScopes
{
    public const string OpenId = "openid";
    public const string Profile = "profile";
    public const string Email = "email";
    public const string Roles = "roles";
    public const string OfflineAccess = "offline_access";

    public static readonly IReadOnlyList<string> All = [OpenId, Profile, Email, Roles, OfflineAccess];

    public static bool IsKnown(string? scope) => scope is not null && All.Contains(scope);
}
