namespace IdentityHub.Api.Authentication;

public static class OidcSessionDefaults
{
    public const string Scheme = "IdentityHub.Idp";
    public const string SubjectClaim = "sub";
    public const string AuthTimeClaim = "auth_time";
    public const string TokenVersionClaim = "tv";
    public const string SessionIdClaim = "sid";
}
