namespace IdentityHub.Application.Telemetry;

public static class SpanNames
{
    public const string AuditWrite = "audit.write";
    public const string AuditVerify = "audit.verify";
    public const string AuthRefresh = "auth.refresh";
    public const string EmailSend = "email.send";
    public const string CleanupRun = "cleanup.run";
    public const string BackupRun = "backup.run";
    public const string OidcKeysMaintenance = "oidc_keys.maintenance";
    public const string AccessRequestsExpire = "access_requests.expire";

    public const string EmailKindTag = "identityhub.email.kind";
    public const string EmailAttemptsTag = "identityhub.email.attempts";
    public const string CleanupRefreshTokensTag = "identityhub.cleanup.refresh_tokens";
    public const string CleanupOidcTag = "identityhub.cleanup.oidc";
    public const string ExpiredCountTag = "identityhub.access_requests.expired";
    public const string AuditCheckedCountTag = "identityhub.audit.checked";
}
