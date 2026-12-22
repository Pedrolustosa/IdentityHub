namespace IdentityHub.Infrastructure.Telemetry;

public static class MetricNames
{
    public const string Logins = "identityhub.auth.logins";
    public const string LoginDuration = "identityhub.auth.login.duration";
    public const string Refresh = "identityhub.auth.refresh";
    public const string Lockouts = "identityhub.auth.lockouts";
    public const string UnknownAccountAuditSuppressed = "identityhub.auth.unknown_account_audit_suppressed";
    public const string TwoFactorFailures = "identityhub.auth.two_factor_failures";
    public const string PasswordChanges = "identityhub.auth.password_changes";
    public const string RefreshReuseDetected = "identityhub.security.refresh_reuse_detected";
    public const string PrivilegeEscalationBlocked = "identityhub.security.privilege_escalation_blocked";
    public const string AuditWriteFailures = "identityhub.audit.write_failures";
    public const string AuditIntegrityBroken = "identityhub.audit.integrity_broken";
    public const string AuditWriteDuration = "identityhub.audit.write.duration";
    public const string EmailQueueLength = "identityhub.email.queue.length";
    public const string EmailDeliveryFailures = "identityhub.email.delivery_failures";
    public const string EmailQueueFull = "identityhub.email.queue_full";
    public const string BackupRuns = "identityhub.backup.runs";
    public const string BackupLastSuccessAge = "identityhub.backup.last_success_age";
    public const string CleanupRuns = "identityhub.cleanup.runs";
    public const string CleanupDeleted = "identityhub.cleanup.deleted";
    public const string AccessRequests = "identityhub.access_requests";
    public const string ApiKeysRevoked = "identityhub.security.api_keys_revoked";

    public const string ResultTag = "result";
    public const string SourceTag = "source";
    public const string OperationTag = "operation";
    public const string KindTag = "kind";
    public const string EventTag = "event";
    public const string ReasonTag = "reason";

    public static readonly IReadOnlyList<string> AllowedTags =
        [ResultTag, SourceTag, OperationTag, KindTag, EventTag, ReasonTag];
}
