namespace IdentityHub.Api.Security;

public enum RefreshCookieSecurePolicy
{
    Always,
    SameAsRequest
}

public sealed class RefreshCookieOptions
{
    public const string SectionName = "Auth:RefreshCookie";
    public const string SchemeName = "RefreshCookie";
    public const string SecurePrefix = "__Secure-";
    public const string SecureName = SecurePrefix + "IdentityHub.Refresh";
    public const string InsecureName = "IdentityHub.Refresh";
    public const string AuthPath = "/api/auth";

    public string? Name { get; set; }

    public SameSiteMode SameSite { get; set; } = SameSiteMode.Strict;

    public RefreshCookieSecurePolicy Secure { get; set; } = RefreshCookieSecurePolicy.Always;

    public bool AllowCrossSite { get; set; }

    public string? Path { get; set; }
}
