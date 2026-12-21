using System.Diagnostics.Metrics;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Telemetry;

public sealed class IdentityHubGauges
{
    private readonly EmailQueue queue;
    private readonly BackupState backup;
    private readonly IOptions<BackupSettings> backupOptions;
    private readonly TimeProvider timeProvider;

    public IdentityHubGauges(
        IMeterFactory meterFactory,
        EmailQueue queue,
        BackupState backup,
        IOptions<BackupSettings> backupOptions,
        TimeProvider timeProvider)
    {
        this.queue = queue;
        this.backup = backup;
        this.backupOptions = backupOptions;
        this.timeProvider = timeProvider;

        var meter = meterFactory.Create(IdentityHubTelemetry.Name);

        meter.CreateObservableGauge(
            MetricNames.EmailQueueLength, ObserveQueueLength, "{email}", "Emails waiting in the delivery queue.");
        meter.CreateObservableGauge(
            MetricNames.BackupLastSuccessAge, ObserveBackupAge, "s", "Seconds since the last successful backup.");
    }

    public IEnumerable<Measurement<long>> ObserveQueueLength()
    {
        try
        {
            return [new Measurement<long>(queue.Count)];
        }
        catch (Exception)
        {
            return [];
        }
    }

    public IEnumerable<Measurement<double>> ObserveBackupAge()
    {
        try
        {
            if (!backupOptions.Value.Enabled || backup.LastSuccessAtUtc is not { } last)
            {
                return [];
            }

            var age = timeProvider.GetUtcNow().UtcDateTime - last;

            return [new Measurement<double>(Math.Max(age.TotalSeconds, 0))];
        }
        catch (Exception)
        {
            return [];
        }
    }
}
