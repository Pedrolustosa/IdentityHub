using System.Diagnostics;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Cleanup;

public class TokenCleanupHostedService(
    IServiceScopeFactory scopeFactory,
    TokenCleanupState state,
    IOptions<CleanupSettings> options,
    TimeProvider timeProvider,
    IOperationsMetrics metrics,
    ILogger<TokenCleanupHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(15);

    public async Task<CleanupResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var stopwatch = Stopwatch.StartNew();
        var refreshRemoved = 0;
        long oidcTokens = 0;
        long oidcAuthorizations = 0;
        string? oidcFailure = null;
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.CleanupRun);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var refreshTokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenRepository>();
            var cutoff = now.UtcDateTime.AddDays(-Math.Max(settings.RefreshTokenRetentionDays, 1));

            int batch;
            do
            {
                batch = await refreshTokens.DeleteStaleAsync(cutoff, Math.Max(settings.BatchSize, 1), cancellationToken);
                refreshRemoved += batch;
            }
            while (batch >= settings.BatchSize);

            var throttlesRemoved = await scope.ServiceProvider.GetRequiredService<ILoginThrottle>()
                .DeleteStaleAsync(cancellationToken);

            try
            {
                var pruner = scope.ServiceProvider.GetRequiredService<IOidcTokenPruner>();
                var oidcCutoff = now.AddDays(-Math.Max(settings.OidcRetentionDays, 1));
                (oidcTokens, oidcAuthorizations) = await pruner.PruneAsync(oidcCutoff, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError("CLEANUP_FAILED exception={ExceptionType}", exception.GetType().Name);
                oidcFailure = exception.GetType().FullName ?? exception.GetType().Name;
            }

            stopwatch.Stop();
            state.RecordSuccess(now.UtcDateTime);
            logger.LogInformation(
                "CLEANUP_COMPLETED refreshTokens={RefreshTokens} loginThrottles={LoginThrottles} oidcTokens={OidcTokens} oidcAuthorizations={OidcAuthorizations} durationMs={DurationMs}",
                refreshRemoved,
                throttlesRemoved,
                oidcTokens,
                oidcAuthorizations,
                stopwatch.ElapsedMilliseconds);
            metrics.CleanupDeleted(CleanupKind.RefreshTokens, refreshRemoved);
            metrics.CleanupDeleted(CleanupKind.Oidc, oidcTokens + oidcAuthorizations);
            metrics.CleanupCompleted(oidcFailure is null);
            activity?.SetTag(SpanNames.CleanupRefreshTokensTag, refreshRemoved);
            activity?.SetTag(SpanNames.CleanupOidcTag, oidcTokens + oidcAuthorizations);

            if (oidcFailure is null)
            {
                activity.SetOk();
            }
            else
            {
                activity.SetFailed(oidcFailure);
            }

            return new CleanupResult(refreshRemoved, oidcTokens, oidcAuthorizations, stopwatch.Elapsed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            state.RecordFailure(now.UtcDateTime);
            logger.LogError("CLEANUP_FAILED exception={ExceptionType}", exception.GetType().Name);
            metrics.CleanupCompleted(false);
            activity.RecordFailure(exception);
            throw;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        state.MarkStarted(timeProvider.GetUtcNow().UtcDateTime);

        try
        {
            await Task.Delay(StartupDelay, timeProvider, stoppingToken);
            using var timer = new PeriodicTimer(
                TimeSpan.FromHours(Math.Max(options.Value.IntervalHours, 1)), timeProvider);

            do
            {
                try
                {
                    await RunOnceAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}

public readonly record struct CleanupResult(
    int RefreshTokensRemoved,
    long OidcTokensRemoved,
    long OidcAuthorizationsRemoved,
    TimeSpan Duration);
