using IdentityHub.Application.Abstractions;

namespace IdentityHub.Infrastructure.Health;

public class AuditHealthCheck(IAuditHealth health, TimeProvider timeProvider) : ReadinessCheck
{
    public static readonly TimeSpan RecentFailureWindow = TimeSpan.FromHours(1);

    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        var status = health.GetStatus();

        return Task.FromResult(
            status.Integrity.Verified == false ? "The audit log integrity is broken."
            : status.LastWriteFailureAtUtc > timeProvider.GetUtcNow().UtcDateTime - RecentFailureWindow
                ? "Audit entries could not be written recently."
            : null);
    }
}
