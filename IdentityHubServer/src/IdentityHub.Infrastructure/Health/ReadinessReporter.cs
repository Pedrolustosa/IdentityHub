using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Responses;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace IdentityHub.Infrastructure.Health;

public sealed class ReadinessReporter(HealthCheckService checks, TimeProvider timeProvider) : IReadinessReporter
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile HealthReportResponse? last;

    public async Task<HealthReportResponse> GetAsync(CancellationToken cancellationToken)
    {
        if (FindRecent() is { } recent)
        {
            return recent;
        }

        await gate.WaitAsync(cancellationToken);

        try
        {
            return FindRecent() ?? (last = Map(await checks.CheckHealthAsync(CancellationToken.None)));
        }
        finally
        {
            gate.Release();
        }
    }

    private HealthReportResponse? FindRecent() =>
        last is { } report && Now() - report.CheckedAtUtc < CacheLifetime ? report : null;

    private HealthReportResponse Map(HealthReport report) => new(
        report.Status.ToString(),
        Now(),
        report.Entries
            .Select(entry => new HealthCheckResponse(
                entry.Key,
                entry.Value.Status.ToString(),
                Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                entry.Value.Description))
            .ToList());

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;
}
