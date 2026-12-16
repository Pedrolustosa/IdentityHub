using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Health;

public class BackupHealthCheck(BackupState state, IOptions<BackupSettings> options, TimeProvider timeProvider) : ReadinessCheck
{
    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(options.Value.Enabled ? FindProblem() : null);
    }

    private string? FindProblem()
    {
        if (state.LastSuccessAtUtc is not { } lastSuccess)
        {
            return "There is no successful backup yet.";
        }

        if (timeProvider.GetUtcNow().UtcDateTime - lastSuccess >= TimeSpan.FromHours(2 * options.Value.IntervalHours))
        {
            return "The last successful backup is too old.";
        }

        return state.LastFailureAtUtc > lastSuccess ? "The last backup failed." : null;
    }
}
