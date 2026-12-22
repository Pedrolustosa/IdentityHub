using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Services;

public class AccessExpirationService(
    IServiceScopeFactory scopeFactory,
    IOptions<AccessRequestSettings> options,
    TimeProvider timeProvider,
    ISecurityMetrics metrics,
    ILogger<AccessExpirationService> logger) : BackgroundService
{
    public const int BatchSize = 200;

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.AccessRequestsExpire);

        try
        {
            var expired = await ExpireAsync(cancellationToken);

            activity?.SetTag(SpanNames.ExpiredCountTag, expired);
            activity.SetOk();

            return expired;
        }
        catch (Exception exception) when (activity.RecordFailure(exception))
        {
            throw;
        }
    }

    private async Task<int> ExpireAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var requests = scope.ServiceProvider.GetRequiredService<IAccessRequestRepository>();
        var permissions = scope.ServiceProvider.GetRequiredService<IPermissionService>();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionInvalidator>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var pendingCutoff = now.AddHours(-Math.Max(options.Value.PendingExpirationHours, 1));
        var expirable = await requests.ListExpirableAsync(now, pendingCutoff, BatchSize, cancellationToken);
        var expired = 0;

        foreach (var request in expirable)
        {
            try
            {
                var wasGrant = request.Status == AccessRequestStatus.Approved;
                var endedAt = wasGrant ? request.GrantExpiresAt!.Value : now;

                if (!await requests.TryExpireAsync(request, endedAt, cancellationToken))
                {
                    continue;
                }

                expired++;
                metrics.AccessRequestChanged(AccessRequestEvent.Expired);

                if (wasGrant)
                {
                    permissions.InvalidateUser(request.RequesterId);
                    sessions.InvalidateUser(request.RequesterId);
                }

                await audit.TryRecordAsync(
                    new AuditEntry(
                        AuditAction.AccessExpired,
                        null,
                        null,
                        request.RequesterId,
                        request.RequesterEmail,
                        null,
                        null,
                        $"{request.RoleName} ({request.GrantedHours ?? request.RequestedHours}h)",
                        true),
                    cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(
                    "ACCESS_EXPIRATION_ITEM_FAILED exception={ExceptionType}", exception.GetType().Name);
            }
        }

        return expired;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(options.Value.SweepIntervalSeconds, 1));
        using var timer = new PeriodicTimer(interval, timeProvider);

        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError("ACCESS_EXPIRATION_SWEEP_FAILED exception={ExceptionType}", exception.GetType().Name);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
