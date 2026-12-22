using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using static IdentityHub.Tests.AccessRequestTestContext;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public sealed class AccessExpirationServiceTests
{
    private readonly CapturingLoggerProvider logs = new();

    private AccessExpirationService CreateService(AccessRequestTestContext test) =>
        new(
            test.Root.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccessRequestSettings { PendingExpirationHours = PendingHours }),
            test.Clock,
            test.Telemetry.Metrics,
            new LoggerFactory([logs]).CreateLogger<AccessExpirationService>());

    [Fact]
    public async Task Sweep_ExpiresEndedGrantsAndStalePendingRequests_InvalidatesAndAudits()
    {
        using var test = new AccessRequestTestContext();
        var now = test.Clock.UtcNow;
        var endedGrant = Granted(WeakReviewer, AuditorRole, "Auditor", now.AddHours(-5), 2);
        var activeGrant = Granted(Requester, SupportRole, "Support", now.AddHours(-1), 4);
        var stalePending = Pending(Requester, BillingRole, "Billing", now.AddHours(-PendingHours - 1));
        var freshPending = Pending(Requester, AnalystRole, "Analyst", now.AddHours(-1));
        test.AddRaw(endedGrant);
        test.AddRaw(activeGrant);
        test.AddRaw(stalePending);
        test.AddRaw(freshPending);

        Assert.Equal([Permissions.AccessReview], (await test.PermissionsOfAsync(WeakReviewer)).Permissions);
        test.AddRaw(Granted(WeakReviewer, BillingRole, "Billing", now, 2));
        Assert.DoesNotContain(Permissions.DashboardRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        var expired = await CreateService(test).SweepAsync(CancellationToken.None);

        Assert.Equal(2, expired);

        var ended = await test.ReloadAsync(endedGrant.Id);
        Assert.Equal(AccessRequestStatus.Expired, ended.Status);
        Assert.Equal(endedGrant.GrantExpiresAt, ended.EndedAt);

        var stale = await test.ReloadAsync(stalePending.Id);
        Assert.Equal(AccessRequestStatus.Expired, stale.Status);
        Assert.Equal(now, stale.EndedAt);

        Assert.Equal(AccessRequestStatus.Approved, (await test.ReloadAsync(activeGrant.Id)).Status);
        Assert.Equal(AccessRequestStatus.Pending, (await test.ReloadAsync(freshPending.Id)).Status);

        Assert.Contains(Permissions.DashboardRead, (await test.PermissionsOfAsync(WeakReviewer)).Permissions);

        Assert.Equal([$"invalidate {WeakReviewer}"], test.SessionEvents);
        Assert.Equal(1, await test.TokenVersionAsync(WeakReviewer));
        Assert.Equal(0, await test.TokenVersionAsync(Requester));

        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.AccessExpired
                    && entry.ActorUserId == null
                    && entry.Succeeded
                    && !entry.Details!.Contains("incident")),
                It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.TargetUserId == WeakReviewer && entry.Details == "Auditor (2h)"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Sweep_IsIdempotent()
    {
        using var test = new AccessRequestTestContext();
        test.AddRaw(Granted(WeakReviewer, AuditorRole, "Auditor", test.Clock.UtcNow.AddHours(-5), 2));
        var service = CreateService(test);

        Assert.Equal(1, await service.SweepAsync(CancellationToken.None));
        Assert.Equal(0, await service.SweepAsync(CancellationToken.None));
        Assert.Equal("expired", test.Telemetry.Single(MetricNames.AccessRequests).Tag(MetricNames.EventTag));
    }

    [Fact]
    public async Task Sweep_FailureOnOneRecord_DoesNotStopTheOthers()
    {
        var permissions = new Mock<IPermissionService>();
        permissions.Setup(service => service.InvalidateUser(Requester)).Throws(new InvalidOperationException("boom"));

        using var test = new AccessRequestTestContext(configure: services => services.AddScoped(_ => permissions.Object));
        var now = test.Clock.UtcNow;
        var failing = Granted(Requester, SupportRole, "Support", now.AddHours(-10), 2);
        var healthy = Granted(WeakReviewer, AuditorRole, "Auditor", now.AddHours(-5), 2);
        test.AddRaw(failing);
        test.AddRaw(healthy);

        var expired = await CreateService(test).SweepAsync(CancellationToken.None);

        Assert.Equal(2, expired);
        Assert.Equal(AccessRequestStatus.Expired, (await test.ReloadAsync(healthy.Id)).Status);
        permissions.Verify(service => service.InvalidateUser(WeakReviewer), Times.Once);
        test.Audit.Verify(
            audit => audit.RecordAsync(
                It.Is<AuditEntry>(entry => entry.Action == AuditAction.AccessExpired && entry.TargetUserId == WeakReviewer),
                It.IsAny<CancellationToken>()),
            Times.Once);
        var entry = StableLog.Single(
            logs, LogLevel.Error, "ACCESS_EXPIRATION_ITEM_FAILED", nameof(InvalidOperationException), "boom");
        Assert.DoesNotContain(failing.Id.ToString(), entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Requester, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SweepLoopFailure_IsLoggedAndTheServiceKeepsRunning()
    {
        var requests = new Mock<IAccessRequestRepository>();
        requests.Setup(repository => repository.ListExpirableAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("sweep secret"));

        using var test = new AccessRequestTestContext(configure: services => services.AddScoped(_ => requests.Object));
        using var service = CreateService(test);

        await service.StartAsync(CancellationToken.None);

        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (!logs.Logs.Any(log => log.Message.StartsWith("ACCESS_EXPIRATION_SWEEP_FAILED", StringComparison.Ordinal))
            && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.False(service.ExecuteTask!.IsCompleted);
        await service.StopAsync(CancellationToken.None);

        StableLog.Single(
            logs, LogLevel.Error, "ACCESS_EXPIRATION_SWEEP_FAILED", nameof(InvalidOperationException), "sweep secret");
    }
}
