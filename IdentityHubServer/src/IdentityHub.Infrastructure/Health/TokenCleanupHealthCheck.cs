using IdentityHub.Infrastructure.Cleanup;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Health;

public class TokenCleanupHealthCheck(
    TokenCleanupState state,
    IOptions<CleanupSettings> options,
    TimeProvider timeProvider) : ReadinessCheck
{
    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(options.Value.Enabled ? FindProblem() : null);
    }

    private string? FindProblem()
    {
        var maxAge = TimeSpan.FromHours(3 * Math.Max(options.Value.IntervalHours, 1));
        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (state.LastSuccessAtUtc is { } lastSuccess)
        {
            return now - lastSuccess >= maxAge
                ? "The last successful token cleanup is too old."
                : null;
        }

        if (state.StartedAtUtc is { } started && now - started >= maxAge)
        {
            return "There is no successful token cleanup yet.";
        }

        return null;
    }
}
