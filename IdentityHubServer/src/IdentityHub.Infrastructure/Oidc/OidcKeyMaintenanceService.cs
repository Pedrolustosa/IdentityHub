using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Oidc;

public class OidcKeyMaintenanceService(
    OidcKeyStore store,
    IServiceScopeFactory scopeFactory,
    IOptions<OidcSettings> options,
    TimeProvider timeProvider,
    ILogger<OidcKeyMaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.OidcKeysMaintenance);

        try
        {
            if (IsRotationDue())
            {
                using var scope = scopeFactory.CreateScope();

                await scope.ServiceProvider
                    .GetRequiredService<ICommandHandler<RotateOidcKeysCommand, OidcKeysResponse>>()
                    .HandleAsync(new RotateOidcKeysCommand(null, null, null), cancellationToken);
            }

            await store.RemoveExpiredAsync(cancellationToken);
            activity.SetOk();
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("OIDC_KEY_MAINTENANCE_FAILED exception={ExceptionType}", exception.GetType().Name);
            activity.RecordFailure(exception);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);

        try
        {
            do
            {
                await RunAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private bool IsRotationDue()
    {
        var days = options.Value.KeyRotationDays;

        return days > 0
            && store.Select(OidcKeyType.Signing)[0].Metadata.CreatedAt.AddDays(days) <= timeProvider.GetUtcNow().UtcDateTime;
    }
}
