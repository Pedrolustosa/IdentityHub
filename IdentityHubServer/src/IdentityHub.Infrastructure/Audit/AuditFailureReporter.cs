using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Audit;

public sealed class AuditFailureReporter(AuditHealth health, ILogger<AuditFailureReporter> logger)
{
    public const string UnknownEvent = "unknown";

    public void Report(string eventName, Exception exception)
    {
        health.RecordWriteFailure(eventName);
        logger.LogError(
            "AUDIT_WRITE_FAILED event={AuditEvent} exception={ExceptionType}", eventName, exception.GetType().Name);
    }
}
