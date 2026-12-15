using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Audit;

public class AuditIntegrityHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<AuditSettings> options,
    TimeProvider timeProvider,
    ILogger<AuditIntegrityHostedService> logger) : BackgroundService
{
    public async Task VerifyAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IAuditIntegrityVerifier>().VerifyAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("AUDIT_VERIFICATION_FAILED exception={ExceptionType}", exception.GetType().Name);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.VerifyIntervalMinutes <= 0)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.VerifyIntervalMinutes), timeProvider);

        try
        {
            do
            {
                await VerifyAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
