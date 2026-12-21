namespace IdentityHub.Application.Telemetry;

public interface IOperationsMetrics
{
    void AuditWriteFailed();

    void AuditIntegrityBroken();

    void AuditWriteCompleted(TimeSpan duration);

    void EmailDeliveryFailed();

    void EmailQueueFull();

    void BackupCompleted(bool succeeded);

    void CleanupCompleted(bool succeeded);

    void CleanupDeleted(CleanupKind kind, long count);
}
