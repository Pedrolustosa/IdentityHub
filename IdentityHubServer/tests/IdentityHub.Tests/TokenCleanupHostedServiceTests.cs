using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Cleanup;
using IdentityHub.Infrastructure.Health;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class TokenCleanupHostedServiceTests : IDisposable
{
    private readonly MetricCollector telemetry = new();

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 1, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly TokenCleanupState state = new();
    private readonly Mock<IRefreshTokenRepository> refreshTokens = new();
    private readonly Mock<IOidcTokenPruner> pruner = new();
    private readonly Mock<ILoginThrottle> throttles = TestData.LoginThrottle();

    private TokenCleanupHostedService CreateService(CleanupSettings settings, ILoggerFactory loggerFactory)
    {
        var services = new ServiceCollection();
        services.AddSingleton(refreshTokens.Object);
        services.AddSingleton(pruner.Object);
        services.AddSingleton(throttles.Object);
        var provider = services.BuildServiceProvider();

        return new TokenCleanupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            state,
            Options.Create(settings),
            time,
            telemetry.Metrics,
            loggerFactory.CreateLogger<TokenCleanupHostedService>());
    }

    private static Task<HealthCheckResult> CheckAsync(IHealthCheck check) =>
        check.CheckHealthAsync(
            new HealthCheckContext
            {
                Registration = new HealthCheckRegistration("token-cleanup", check, HealthStatus.Degraded, null)
            });

    [Fact]
    public async Task RunOnce_DeletesStaleRefreshTokensAndPrunesOidc()
    {
        var settings = new CleanupSettings
        {
            Enabled = true,
            IntervalHours = 24,
            RefreshTokenRetentionDays = 30,
            OidcRetentionDays = 14,
            BatchSize = 2
        };
        refreshTokens.SetupSequence(repository => repository.DeleteStaleAsync(
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(2)
            .ReturnsAsync(1);
        pruner.Setup(service => service.PruneAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((3L, 4L));
        using var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

        var result = await CreateService(settings, loggerFactory).RunOnceAsync(CancellationToken.None);

        Assert.Equal(3, result.RefreshTokensRemoved);
        Assert.Equal(3, result.OidcTokensRemoved);
        Assert.Equal(4, result.OidcAuthorizationsRemoved);
        pruner.Verify(
            service => service.PruneAsync(time.GetUtcNow().AddDays(-14), It.IsAny<CancellationToken>()),
            Times.Once);
        refreshTokens.Verify(
            repository => repository.DeleteStaleAsync(
                time.GetUtcNow().UtcDateTime.AddDays(-30), 2, It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        Assert.Contains(logs.Logs, log => log.Message.StartsWith("CLEANUP_COMPLETED", StringComparison.Ordinal));
        Assert.NotNull(state.LastSuccessAtUtc);
        Assert.Equal("success", telemetry.Single(MetricNames.CleanupRuns).Tag(MetricNames.ResultTag));
        Assert.Equal(
            [("refresh_tokens", 3d), ("oidc", 7d)],
            telemetry.Of(MetricNames.CleanupDeleted).Select(item => (item.Tag(MetricNames.KindTag), item.Value)).ToList());
    }

    [Fact]
    public async Task RunOnce_WhenOidcPruneFails_StillCompletesRefreshCleanup()
    {
        refreshTokens.Setup(repository => repository.DeleteStaleAsync(
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        pruner.Setup(service => service.PruneAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("oidc down"));
        using var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

        var result = await CreateService(new CleanupSettings(), loggerFactory).RunOnceAsync(CancellationToken.None);

        Assert.Equal(0, result.RefreshTokensRemoved);
        Assert.Contains(logs.Logs, log => log.Message.StartsWith("CLEANUP_FAILED", StringComparison.Ordinal));
        Assert.Contains(logs.Logs, log => log.Message.StartsWith("CLEANUP_COMPLETED", StringComparison.Ordinal));
        Assert.NotNull(state.LastSuccessAtUtc);
        Assert.Equal("failure", telemetry.Single(MetricNames.CleanupRuns).Tag(MetricNames.ResultTag));
    }

    [Fact]
    public async Task RunOnce_WhenRefreshCleanupFails_LogsFailure()
    {
        refreshTokens.Setup(repository => repository.DeleteStaleAsync(
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("db down"));
        using var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(new CleanupSettings(), loggerFactory).RunOnceAsync(CancellationToken.None));

        Assert.Contains(logs.Logs, log => log.Message.StartsWith("CLEANUP_FAILED", StringComparison.Ordinal));
        Assert.NotNull(state.LastFailureAtUtc);
        Assert.Equal("failure", telemetry.Single(MetricNames.CleanupRuns).Tag(MetricNames.ResultTag));
        Assert.Empty(telemetry.Of(MetricNames.CleanupDeleted));
    }

    [Fact]
    public async Task HealthCheck_CoversMissingOldAndDisabledCleanup()
    {
        var enabled = Options.Create(new CleanupSettings { Enabled = true, IntervalHours = 24 });
        var check = new TokenCleanupHealthCheck(state, enabled, time);

        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(check)).Status);

        state.MarkStarted(time.GetUtcNow().UtcDateTime);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(check)).Status);

        time.Advance(TimeSpan.FromHours(72));
        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(check)).Status);

        state.RecordSuccess(time.GetUtcNow().UtcDateTime);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(check)).Status);

        time.Advance(TimeSpan.FromHours(72));
        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(check)).Status);

        var disabled = new TokenCleanupHealthCheck(
            state, Options.Create(new CleanupSettings { Enabled = false }), time);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(disabled)).Status);
    }

    public void Dispose() => telemetry.Dispose();
}
