using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Responses;

namespace IdentityHub.Infrastructure.Audit;

public sealed class AuditHealth(TimeProvider timeProvider) : IAuditHealth
{
    private readonly Lock gate = new();
    private AuditStatusResponse status = new(0, null, null, new AuditIntegrityResponse(null, null, null, null));

    public AuditStatusResponse GetStatus()
    {
        lock (gate)
        {
            return status;
        }
    }

    public void RecordWriteFailure(string eventName)
    {
        lock (gate)
        {
            status = status with
            {
                WriteFailures = status.WriteFailures + 1,
                LastWriteFailureAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                LastWriteFailureEvent = eventName
            };
        }
    }

    public void RecordVerification(AuditVerificationResponse verification)
    {
        lock (gate)
        {
            status = status with
            {
                Integrity = new AuditIntegrityResponse(
                    verification.Verified,
                    timeProvider.GetUtcNow().UtcDateTime,
                    verification.FirstBrokenSequence,
                    verification.Reason)
            };
        }
    }
}
