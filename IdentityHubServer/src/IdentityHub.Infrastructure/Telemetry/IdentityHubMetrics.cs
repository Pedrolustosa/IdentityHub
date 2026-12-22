using System.Diagnostics.Metrics;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Infrastructure.Telemetry;

public sealed class IdentityHubMetrics : IAuthMetrics, ISecurityMetrics, IOperationsMetrics
{
    private const string Success = "success";
    private const string Failure = "failure";

    private readonly Counter<long> logins;
    private readonly Histogram<double> loginDuration;
    private readonly Counter<long> refresh;
    private readonly Counter<long> lockouts;
    private readonly Counter<long> unknownAccountAuditSuppressed;
    private readonly Counter<long> twoFactorFailures;
    private readonly Counter<long> passwordChanges;
    private readonly Counter<long> refreshReuse;
    private readonly Counter<long> privilegeEscalation;
    private readonly Counter<long> apiKeysRevoked;
    private readonly Counter<long> accessRequests;
    private readonly Counter<long> auditWriteFailures;
    private readonly Counter<long> auditIntegrityBroken;
    private readonly Histogram<double> auditWriteDuration;
    private readonly Counter<long> emailDeliveryFailures;
    private readonly Counter<long> emailQueueFull;
    private readonly Counter<long> backupRuns;
    private readonly Counter<long> cleanupRuns;
    private readonly Counter<long> cleanupDeleted;

    public IdentityHubMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(IdentityHubTelemetry.Name);

        logins = meter.CreateCounter<long>(MetricNames.Logins, "{login}", "Login attempts by final result.");
        loginDuration = meter.CreateHistogram<double>(MetricNames.LoginDuration, "s", "Duration of the login use case.");
        refresh = meter.CreateCounter<long>(MetricNames.Refresh, "{refresh}", "Refresh token renewals by result.");
        lockouts = meter.CreateCounter<long>(MetricNames.Lockouts, "{lockout}", "Accounts locked after failed attempts.");
        unknownAccountAuditSuppressed = meter.CreateCounter<long>(
            MetricNames.UnknownAccountAuditSuppressed, "{event}",
            "Failed logins for unknown accounts left out of the audit trail after the per-origin limit.");
        twoFactorFailures = meter.CreateCounter<long>(
            MetricNames.TwoFactorFailures, "{failure}", "Failed two-factor verifications.");
        passwordChanges = meter.CreateCounter<long>(
            MetricNames.PasswordChanges, "{change}", "Completed password changes and resets.");
        refreshReuse = meter.CreateCounter<long>(
            MetricNames.RefreshReuseDetected, "{event}", "Rotated refresh tokens presented again.");
        privilegeEscalation = meter.CreateCounter<long>(
            MetricNames.PrivilegeEscalationBlocked, "{event}", "Operations denied by the privilege policy.");
        apiKeysRevoked = meter.CreateCounter<long>(
            MetricNames.ApiKeysRevoked, "{key}", "API keys revoked together with other credentials.");
        accessRequests = meter.CreateCounter<long>(
            MetricNames.AccessRequests, "{event}", "Temporary access request transitions.");
        auditWriteFailures = meter.CreateCounter<long>(
            MetricNames.AuditWriteFailures, "{failure}", "Audit events that could not be written.");
        auditIntegrityBroken = meter.CreateCounter<long>(
            MetricNames.AuditIntegrityBroken, "{event}", "Audit chain verifications that found a broken chain.");
        auditWriteDuration = meter.CreateHistogram<double>(
            MetricNames.AuditWriteDuration, "s", "Duration of audited transactions, including the chain lock wait.");
        emailDeliveryFailures = meter.CreateCounter<long>(
            MetricNames.EmailDeliveryFailures, "{email}", "Emails dropped after the last delivery attempt.");
        emailQueueFull = meter.CreateCounter<long>(
            MetricNames.EmailQueueFull, "{email}", "Emails rejected because the queue was full.");
        backupRuns = meter.CreateCounter<long>(MetricNames.BackupRuns, "{run}", "Database backup runs by result.");
        cleanupRuns = meter.CreateCounter<long>(MetricNames.CleanupRuns, "{run}", "Token cleanup runs by result.");
        cleanupDeleted = meter.CreateCounter<long>(
            MetricNames.CleanupDeleted, "{item}", "Items removed by the token cleanup.");
    }

    public void LoginCompleted(LoginOutcome outcome, TimeSpan duration)
    {
        var tag = new KeyValuePair<string, object?>(MetricNames.ResultTag, Value(outcome));

        logins.Add(1, tag);
        loginDuration.Record(duration.TotalSeconds, tag);
    }

    public void RefreshCompleted(RefreshOutcome outcome) =>
        refresh.Add(1, new KeyValuePair<string, object?>(MetricNames.ResultTag, Value(outcome)));

    public void AccountLocked() => lockouts.Add(1);

    public void UnknownAccountAuditSuppressed() => unknownAccountAuditSuppressed.Add(1);

    public void TwoFactorFailed() => twoFactorFailures.Add(1);

    public void PasswordChanged(PasswordChangeSource source) =>
        passwordChanges.Add(1, new KeyValuePair<string, object?>(MetricNames.SourceTag, Value(source)));

    public void RefreshReuseDetected() => refreshReuse.Add(1);

    public void PrivilegeEscalationBlocked(PrivilegeOperation operation) =>
        privilegeEscalation.Add(1, new KeyValuePair<string, object?>(MetricNames.OperationTag, Value(operation)));

    public void ApiKeysRevoked(ApiKeyRevocationReason reason, int count) =>
        apiKeysRevoked.Add(count, new KeyValuePair<string, object?>(MetricNames.ReasonTag, ApiKeyRevocation.Label(reason)));

    public void AccessRequestChanged(AccessRequestEvent change) =>
        accessRequests.Add(1, new KeyValuePair<string, object?>(MetricNames.EventTag, Value(change)));

    public void AuditWriteFailed() => auditWriteFailures.Add(1);

    public void AuditIntegrityBroken() => auditIntegrityBroken.Add(1);

    public void AuditWriteCompleted(TimeSpan duration) => auditWriteDuration.Record(duration.TotalSeconds);

    public void EmailDeliveryFailed() => emailDeliveryFailures.Add(1);

    public void EmailQueueFull() => emailQueueFull.Add(1);

    public void BackupCompleted(bool succeeded) =>
        backupRuns.Add(1, new KeyValuePair<string, object?>(MetricNames.ResultTag, succeeded ? Success : Failure));

    public void CleanupCompleted(bool succeeded) =>
        cleanupRuns.Add(1, new KeyValuePair<string, object?>(MetricNames.ResultTag, succeeded ? Success : Failure));

    public void CleanupDeleted(CleanupKind kind, long count) =>
        cleanupDeleted.Add(count, new KeyValuePair<string, object?>(MetricNames.KindTag, Value(kind)));

    public static string Value(LoginOutcome outcome) => outcome switch
    {
        LoginOutcome.Success => Success,
        LoginOutcome.InvalidCredentials => "invalid_credentials",
        LoginOutcome.Inactive => "inactive",
        LoginOutcome.Locked => "locked",
        LoginOutcome.TwoFactorRequired => "two_factor_required",
        LoginOutcome.EmailNotConfirmed => "email_not_confirmed",
        _ => "unknown"
    };

    public static string Value(RefreshOutcome outcome) => outcome switch
    {
        RefreshOutcome.Success => Success,
        RefreshOutcome.Expired => "expired",
        RefreshOutcome.Invalid => "invalid",
        RefreshOutcome.Reused => "reused",
        RefreshOutcome.Unavailable => "unavailable",
        RefreshOutcome.CsrfRejected => "csrf_rejected",
        _ => "unknown"
    };

    public static string Value(PasswordChangeSource source) => source switch
    {
        PasswordChangeSource.Change => "change",
        PasswordChangeSource.Reset => "reset",
        _ => "unknown"
    };

    public static string Value(PrivilegeOperation operation) => operation switch
    {
        PrivilegeOperation.GrantPermissions => "grant_permissions",
        PrivilegeOperation.ModifyAdminAccount => "modify_admin_account",
        PrivilegeOperation.ApproveAccessRequest => "approve_access_request",
        PrivilegeOperation.SetUserStatus => "set_user_status",
        PrivilegeOperation.RemoveUserRole => "remove_user_role",
        PrivilegeOperation.RemoveRolePermissions => "remove_role_permissions",
        PrivilegeOperation.MakeRoleRequestable => "make_role_requestable",
        PrivilegeOperation.DeleteRole => "delete_role",
        PrivilegeOperation.ChangePublicRole => "change_public_role",
        PrivilegeOperation.ResetTwoFactor => "reset_two_factor",
        _ => "unknown"
    };

    public static string Value(AccessRequestEvent change) => change switch
    {
        AccessRequestEvent.Created => "created",
        AccessRequestEvent.Approved => "approved",
        AccessRequestEvent.Denied => "denied",
        AccessRequestEvent.Cancelled => "cancelled",
        AccessRequestEvent.Revoked => "revoked",
        AccessRequestEvent.Expired => "expired",
        _ => "unknown"
    };

    public static string Value(CleanupKind kind) => kind switch
    {
        CleanupKind.RefreshTokens => "refresh_tokens",
        CleanupKind.Oidc => "oidc",
        _ => "unknown"
    };
}
