using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace IdentityHub.Infrastructure.Health;

public abstract class ReadinessCheck : IHealthCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);

        try
        {
            return await Task.Run(() => CheckAsync(limit.Token), limit.Token).WaitAsync(limit.Token) is { } problem
                ? new HealthCheckResult(context.Registration.FailureStatus, problem)
                : HealthCheckResult.Healthy();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "The check timed out.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "The check failed.");
        }
    }

    protected abstract Task<string?> CheckAsync(CancellationToken cancellationToken);
}
