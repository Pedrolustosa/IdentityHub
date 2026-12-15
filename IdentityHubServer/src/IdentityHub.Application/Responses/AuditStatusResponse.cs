namespace IdentityHub.Application.Responses;

public record AuditStatusResponse(
    long WriteFailures,
    DateTime? LastWriteFailureAtUtc,
    string? LastWriteFailureEvent,
    AuditIntegrityResponse Integrity);

public record AuditIntegrityResponse(
    bool? Verified,
    DateTime? LastVerifiedAtUtc,
    long? FirstBrokenSequence,
    string? Reason);

public record AuditVerificationResponse(
    bool Verified,
    long Checked,
    long? FirstBrokenSequence,
    string? Reason);
