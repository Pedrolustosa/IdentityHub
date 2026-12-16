using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Backup;

public class BackupHostedService(
    SqliteBackupService backups,
    BackupState state,
    IOptions<BackupSettings> options,
    TimeProvider timeProvider,
    ILogger<BackupHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        try
        {
            LoadLastBackup();

            while (true)
            {
                await Task.Delay(TimeUntilNextBackup(), timeProvider, stoppingToken);

                if (!(await backups.RunAsync(stoppingToken)).IsSuccess)
                {
                    await Task.Delay(RetryDelay, timeProvider, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void LoadLastBackup()
    {
        try
        {
            if (backups.FindLastBackup() is { } last)
            {
                state.RecordSuccess(last);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError("BACKUP_FAILED exception={ExceptionType}", exception.GetType().Name);
        }
    }

    private TimeSpan TimeUntilNextBackup()
    {
        if (state.LastSuccessAtUtc is not { } last)
        {
            return TimeSpan.Zero;
        }

        var interval = TimeSpan.FromHours(options.Value.IntervalHours);
        var remaining = last + interval - timeProvider.GetUtcNow().UtcDateTime;

        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining > interval ? interval : remaining;
    }
}
