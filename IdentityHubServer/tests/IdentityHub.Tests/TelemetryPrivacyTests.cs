using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Text.RegularExpressions;
using IdentityHub.Api.Observability;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public sealed partial class TelemetryPrivacyTests
{
    private const string Recipient = "person@identityhub.test";
    private const string Token = "confirmation-token-value";

    [Fact]
    public void EveryInstrumentAndTagValue_StaysInsideTheAllowlist()
    {
        using var telemetry = new MetricCollector();
        var metrics = telemetry.Metrics;

        foreach (var outcome in Enum.GetValues<LoginOutcome>())
        {
            metrics.LoginCompleted(outcome, TimeSpan.FromMilliseconds(5));
        }

        foreach (var outcome in Enum.GetValues<RefreshOutcome>())
        {
            metrics.RefreshCompleted(outcome);
        }

        foreach (var source in Enum.GetValues<PasswordChangeSource>())
        {
            metrics.PasswordChanged(source);
        }

        foreach (var operation in Enum.GetValues<PrivilegeOperation>())
        {
            metrics.PrivilegeEscalationBlocked(operation);
        }

        foreach (var change in Enum.GetValues<AccessRequestEvent>())
        {
            metrics.AccessRequestChanged(change);
        }

        foreach (var kind in Enum.GetValues<CleanupKind>())
        {
            metrics.CleanupDeleted(kind, 2);
        }

        metrics.AccountLocked();
        metrics.TwoFactorFailed();
        metrics.RefreshReuseDetected();
        metrics.AuditWriteFailed();
        metrics.AuditIntegrityBroken();
        metrics.AuditWriteCompleted(TimeSpan.FromMilliseconds(3));
        metrics.EmailDeliveryFailed();
        metrics.EmailQueueFull();
        metrics.BackupCompleted(true);
        metrics.BackupCompleted(false);
        metrics.CleanupCompleted(true);
        metrics.CleanupCompleted(false);
        metrics.ApiKeysRevoked(ApiKeyRevocationReason.PasswordChanged, 1);

        var time = new ManualTimeProvider(new DateTime(2026, 3, 1, 10, 0, 0));
        var backup = new BackupState();
        backup.RecordSuccess(time.UtcNow.AddMinutes(-5));
        _ = new IdentityHubGauges(
            telemetry.Factory,
            new EmailQueue(NullLogger<EmailQueue>.Instance, metrics),
            backup,
            Options.Create(new BackupSettings { Enabled = true }),
            time);
        telemetry.ObserveGauges();

        var names = typeof(MetricNames).GetFields()
            .Where(field => field.IsLiteral
                && !field.Name.EndsWith("Tag", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet();

        Assert.Equal(20, names.Count);
        Assert.Equal(names, telemetry.All.Select(item => item.Instrument).ToHashSet());
        Assert.All(names, name => Assert.Matches(InstrumentName(), name));
        AssertSafeTags(telemetry.All);
        Assert.Contains(telemetry.All, item => item.Tag(MetricNames.ResultTag) == "two_factor_required");
        Assert.DoesNotContain(telemetry.All, item => item.Tags.Values.Any(value => value?.ToString() == "unknown"));
    }

    [Fact]
    public async Task RealFlows_RecordOnlySafeTags()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var telemetry = new MetricCollector(factory.Services.GetRequiredService<IMeterFactory>());

        await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, "Wrong-Password-1");
        await ApiTestFactory.LoginAsync(client, "ghost@identityhub.test", "Wrong-Password-1");
        var login = await ApiTestFactory.ReadAsync(
            await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword));
        var refreshToken = login.GetProperty("auth").GetProperty("refreshToken").GetString()!;
        await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/refresh-token", new { refreshToken });
        await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/refresh-token", new { refreshToken = "not-a-real-token" });
        await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/forgot-password", new { email = TestSecrets.AdminEmail });
        factory.Services.GetRequiredService<IdentityHubGauges>();
        telemetry.ObserveGauges();

        var own = telemetry.All.Where(item => item.Instrument.StartsWith("identityhub.", StringComparison.Ordinal)).ToList();

        Assert.Equal(3, own.Count(item => item.Instrument == MetricNames.Logins));
        Assert.Equal(2, own.Count(item => item.Instrument == MetricNames.Refresh));
        AssertSafeTags(own);
        Assert.DoesNotContain(own, item => item.Tags.Values.Any(value =>
            value?.ToString() is { } text
            && (text.Contains(factory.AdminPassword, StringComparison.Ordinal)
                || text.Contains(refreshToken, StringComparison.Ordinal))));
    }

    [Fact]
    public async Task OwnSpans_CarryOnlyResultsAndErrorTypes()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var spans = new ActivityCollector(IdentityHubTelemetry.Name, "Microsoft.AspNetCore");
        var traceparent = ("traceparent", spans.TraceParent);

        var login = await ApiTestFactory.ReadAsync(
            await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword, traceparent));
        var refreshToken = login.GetProperty("auth").GetProperty("refreshToken").GetString()!;
        Assert.Equal(
            HttpStatusCode.OK,
            (await ApiTestFactory.SendAsync(
                client, HttpMethod.Post, "/api/auth/refresh-token", new { refreshToken }, null, traceparent)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await ApiTestFactory.SendAsync(
                client, HttpMethod.Post, "/api/auth/refresh-token", new { refreshToken = "forged" }, null,
                traceparent)).StatusCode);

        var refreshes = spans.Spans.Where(span => span.OperationName == SpanNames.AuthRefresh).ToList();

        Assert.Equal(2, refreshes.Count);
        Assert.Contains(refreshes, span => span.GetTagItem(IdentityHubTelemetry.ResultTag) as string == "ok");
        Assert.Contains(refreshes, span =>
            span.GetTagItem(IdentityHubTelemetry.ResultTag) as string == "error" && span.Status == ActivityStatusCode.Error);
        AssertSafeSpans(spans.Spans, factory.AdminPassword, refreshToken, TestSecrets.AdminEmail);
    }

    [Fact]
    public async Task FailedEmailDelivery_MarksTheSpanWithTheExceptionTypeOnly()
    {
        using var spans = new ActivityCollector();
        var transport = new ScriptedEmailService((_, _) => throw new IOException($"smtp down for {Recipient} {Token}"));
        var queue = new EmailQueue(NullLogger<EmailQueue>.Instance, TestMetrics.None);
        var service = new EmailDispatchService(
            queue,
            new ServiceCollection().AddSingleton<IEmailService>(transport).BuildServiceProvider()
                .GetRequiredService<IServiceScopeFactory>(),
            new EmailDeliveryPolicy { Workers = 1, Delay = (_, _) => Task.CompletedTask },
            TestMetrics.None,
            NullLogger<EmailDispatchService>.Instance);

        await service.StartAsync(CancellationToken.None);
        queue.Enqueue(EmailMessage.PasswordReset(Recipient, Token, "en"));
        await service.StopAsync(CancellationToken.None);

        var span = spans.Single(SpanNames.EmailSend);

        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Null(span.StatusDescription);
        Assert.Equal("System.IO.IOException", span.GetTagItem(IdentityHubTelemetry.ErrorTypeTag));
        Assert.Equal("reset", span.GetTagItem(SpanNames.EmailKindTag));
        Assert.Equal(EmailDeliveryPolicy.DefaultRetryDelays.Count + 1, span.GetTagItem(SpanNames.EmailAttemptsTag));
        AssertSafeSpans(spans.Spans, Recipient, Token);
    }

    [Fact]
    public async Task ExceptionInsideAnAuditedTransaction_MarksTheSpanWithoutTheMessage()
    {
        using var host = new AuditTestHost();
        using var spans = new ActivityCollector();

        await Assert.ThrowsAsync<InvalidOperationException>(() => host.ScopedAsync(services =>
            services.GetRequiredService<IAuditedTransaction>().ExecuteAsync(
                _ => throw new InvalidOperationException($"failed for {Recipient}"),
                () => AuditTestHost.Entry(),
                CancellationToken.None)));

        var span = spans.Single(SpanNames.AuditWrite);

        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("System.InvalidOperationException", span.GetTagItem(IdentityHubTelemetry.ErrorTypeTag));
        AssertSafeSpans(spans.Spans, Recipient);
    }

    [Fact]
    public async Task UnavailableAudit_MarksTheSpanWithTheStableCode()
    {
        using var host = new AuditTestHost();
        using var spans = new ActivityCollector();
        await host.SqlAsync(AuditTestHost.BlockInserts);

        await host.CreateRoleAsync("Support");

        var span = spans.Single(SpanNames.AuditWrite);

        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("audit_unavailable", span.GetTagItem(IdentityHubTelemetry.ErrorCodeTag));
        Assert.Null(span.GetTagItem(IdentityHubTelemetry.ErrorTypeTag));
        AssertSafeSpans(spans.Spans);
    }

    [Fact]
    public async Task RequestActivity_CarriesTheCorrelationId()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var spans = new ActivityCollector("Microsoft.AspNetCore");

        await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/auth/registration-options", null, null,
            ("traceparent", spans.TraceParent), ("X-Correlation-Id", "corr-telemetry-1"));

        var request = Assert.Single(spans.All, activity => activity.Source.Name == "Microsoft.AspNetCore");
        Assert.Equal("corr-telemetry-1", request.GetTagItem(IdentityHubTelemetry.CorrelationIdTag));
    }

    [Fact]
    public void RequestTagRemoval_DropsQueryUserAgentAndClientAddress()
    {
        using var activity = new Activity("request");
        activity.SetTag("url.query", "?email=person%40identityhub.test");
        activity.SetTag("user_agent.original", "agent");
        activity.SetTag("client.address", "203.0.113.10");
        activity.SetTag("client.port", 50000);
        activity.SetTag("http.route", "api/auth/login");

        TelemetryExtensions.RemoveRequestTags(activity);

        Assert.Equal([("http.route", "api/auth/login")], activity.TagObjects.Select(tag => (tag.Key, tag.Value as string)));
    }

    private static void AssertSafeTags(IEnumerable<CollectedMeasurement> measurements)
    {
        foreach (var measurement in measurements)
        {
            Assert.All(measurement.Tags.Keys, key => Assert.Contains(key, MetricNames.AllowedTags));
            Assert.All(measurement.Tags.Values, value => AssertSafeValue(value?.ToString()));
        }
    }

    private static void AssertSafeSpans(IEnumerable<Activity> spans, params string[] secrets)
    {
        foreach (var span in spans.Where(item => item.Source.Name == IdentityHubTelemetry.Name))
        {
            Assert.Empty(span.Events);
            Assert.Null(span.StatusDescription);
            Assert.All(span.TagObjects, tag => Assert.StartsWith(
                tag.Key == IdentityHubTelemetry.ErrorTypeTag ? "error." : "identityhub.", tag.Key, StringComparison.Ordinal));
            Assert.All(span.TagObjects, tag =>
            {
                var text = tag.Value?.ToString();
                AssertSafeValue(text);
                Assert.All(secrets, secret => Assert.DoesNotContain(secret, text ?? string.Empty, StringComparison.Ordinal));
            });
        }
    }

    private static void AssertSafeValue(string? value)
    {
        if (value is null)
        {
            return;
        }

        Assert.DoesNotContain('@', value);
        Assert.DoesNotMatch(Ipv4(), value);
        Assert.DoesNotMatch(Ipv6(), value);
        Assert.DoesNotMatch(Guid(), value);
    }

    [GeneratedRegex(@"^identityhub(\.[a-z_]+)+$")]
    private static partial Regex InstrumentName();

    [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}\b")]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"[0-9A-Fa-f]{0,4}:[0-9A-Fa-f]{0,4}:[0-9A-Fa-f]{0,4}")]
    private static partial Regex Ipv6();

    [GeneratedRegex(@"[0-9A-Fa-f]{8}-?[0-9A-Fa-f]{4}-?[0-9A-Fa-f]{4}-?[0-9A-Fa-f]{4}-?[0-9A-Fa-f]{12}")]
    private static partial Regex Guid();

    [Fact]
    public async Task BackgroundWork_OpensItsOwnSpans()
    {
        using var spans = new ActivityCollector();
        using (var host = new AuditTestHost())
        {
            await host.RecordAsync(2);
            Assert.True((await host.VerifyAsync()).Verified);
        }

        using (var test = new AccessRequestTestContext())
        {
            await test.GrantAsync(AccessRequestTestContext.SupportRole, 1);
            test.Clock.Advance(TimeSpan.FromHours(2));
            var expiration = new IdentityHub.Infrastructure.Services.AccessExpirationService(
                test.Root.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new AccessRequestSettings { PendingExpirationHours = AccessRequestTestContext.PendingHours }),
                test.Clock,
                test.Telemetry.Metrics,
                NullLogger<IdentityHub.Infrastructure.Services.AccessExpirationService>.Instance);
            Assert.Equal(1, await expiration.SweepAsync(CancellationToken.None));
        }

        var verify = spans.Single(SpanNames.AuditVerify);
        Assert.Equal(IdentityHubTelemetry.ResultOk, verify.GetTagItem(IdentityHubTelemetry.ResultTag));
        Assert.Equal(2L, verify.GetTagItem(SpanNames.AuditCheckedCountTag));
        var expire = spans.Single(SpanNames.AccessRequestsExpire);
        Assert.Equal(1, expire.GetTagItem(SpanNames.ExpiredCountTag));
        AssertSafeSpans(spans.Spans);
    }

    [Fact]
    public async Task FailedCleanup_MarksTheSpanWithTheExceptionType()
    {
        using var spans = new ActivityCollector();
        var refreshTokens = new Mock<IRefreshTokenRepository>();
        refreshTokens.Setup(repository => repository.DeleteStaleAsync(
                It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException($"database at {Recipient}"));
        var provider = new ServiceCollection().AddSingleton(refreshTokens.Object).BuildServiceProvider();
        var cleanup = new IdentityHub.Infrastructure.Cleanup.TokenCleanupHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new IdentityHub.Infrastructure.Cleanup.TokenCleanupState(),
            Options.Create(new CleanupSettings()),
            TimeProvider.System,
            TestMetrics.None,
            NullLogger<IdentityHub.Infrastructure.Cleanup.TokenCleanupHostedService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cleanup.RunOnceAsync(CancellationToken.None));

        var span = spans.Single(SpanNames.CleanupRun);
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal("System.InvalidOperationException", span.GetTagItem(IdentityHubTelemetry.ErrorTypeTag));
        AssertSafeSpans(spans.Spans, Recipient);
    }
}
