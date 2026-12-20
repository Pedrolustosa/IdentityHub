using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Cleanup;
using IdentityHub.Infrastructure.Health;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public sealed class HealthTests : IDisposable
{
    private const string Healthy = """{"status":"Healthy"}""";
    private readonly TemporaryFolder folder = new();

    public void Dispose() => folder.Dispose();

    private static async Task<(HttpStatusCode Status, string Body)> GetAsync(
        HttpClient client, string url, string? token = null, params (string, string)[] headers)
    {
        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Get, url, null, token, headers);

        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password) =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, password)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    private static Task<HealthCheckResult> CheckAsync(IHealthCheck check, HealthStatus failure) =>
        check.CheckHealthAsync(
            new HealthCheckContext { Registration = new HealthCheckRegistration("check", check, failure, null) });

    private static async Task BreakAsync(ApiTestFactory factory, string dependency)
    {
        if (dependency == "keys")
        {
            var store = factory.Services.GetRequiredService<OidcKeyStore>();
            File.Delete(Path.Combine(store.Folder, store.Select(OidcKeyType.Signing)[0].Metadata.File));
            return;
        }

        if (dependency == "migrations")
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
                "DELETE FROM __EFMigrationsHistory WHERE MigrationId = (SELECT MAX(MigrationId) FROM __EFMigrationsHistory)");
            return;
        }

        var connection = factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Default");
        var path = new SqliteConnectionStringBuilder(connection).DataSource;

        for (var attempt = 0; !Directory.Exists(path); attempt++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                File.Delete(path);
                Directory.CreateDirectory(path);
            }
            catch (IOException) when (attempt < 100)
            {
                await Task.Delay(50);
            }
        }
    }

    [Fact]
    public async Task ReadyConfiguration_ReturnsOnlyTheStatusAndDoesNotUseTheRateLimit()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["RateLimiting:GlobalAnonymous:PermitLimit"] = "1" });
        using var client = factory.CreateHttpsClient();

        for (var index = 0; index < 5; index++)
        {
            Assert.Equal((HttpStatusCode.OK, Healthy), await GetAsync(client, "/health/live"));
            Assert.Equal((HttpStatusCode.OK, Healthy), await GetAsync(client, "/health/ready"));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(client, "/api/users/me")).Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await GetAsync(client, "/api/users/me")).Status);
    }

    [Theory]
    [InlineData("database")]
    [InlineData("migrations")]
    [InlineData("keys")]
    public async Task BrokenDependency_Returns503WhileLiveStaysHealthy(string dependency)
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        await BreakAsync(factory, dependency);

        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy"}"""), await GetAsync(client, "/health/ready"));
        Assert.Equal((HttpStatusCode.OK, Healthy), await GetAsync(client, "/health/live"));

        var report = await factory.Services.GetRequiredService<IReadinessReporter>().GetAsync(CancellationToken.None);
        Assert.Equal("Unhealthy", report.Checks.Single(check => check.Name == dependency).Status);
    }

    [Fact]
    public async Task LateBackup_IsDegradedWith200()
    {
        var time = new ManualTimeProvider(DateTime.UtcNow);
        using var logs = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(
            overrides: new()
            {
                ["Backup:Enabled"] = "true",
                ["Backup:Path"] = folder.Combine("backups"),
                ["Backup:IntervalHours"] = "24"
            },
            configure: services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(time);
            });
        using var client = factory.CreateHttpsClient();
        var state = factory.Services.GetRequiredService<BackupState>();

        for (var attempt = 0; attempt < 200 && state.LastSuccessAtUtc is null; attempt++)
        {
            await Task.Delay(50);
        }

        Assert.Equal([], logs.Logs.Where(log => log.Message.StartsWith("BACKUP_FAILED")).Select(log => log.Message));
        Assert.Equal((HttpStatusCode.OK, Healthy), await GetAsync(client, "/health/ready"));

        time.Advance(TimeSpan.FromHours(48));

        Assert.Equal((HttpStatusCode.OK, """{"status":"Degraded"}"""), await GetAsync(client, "/health/ready"));
    }

    [Fact]
    public async Task BackupCheck_CoversMissingAndFailedBackups()
    {
        var time = new ManualTimeProvider(DateTime.UtcNow);
        var state = new BackupState();

        async Task<HealthStatus> StatusAsync(bool enabled) => (await CheckAsync(
            new BackupHealthCheck(state, Options.Create(new BackupSettings { Enabled = enabled }), time),
            HealthStatus.Degraded)).Status;

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(false));
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(true));

        state.RecordSuccess(time.UtcNow);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(true));

        time.Advance(TimeSpan.FromHours(1));
        state.RecordFailure(time.UtcNow);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(true));
    }

    [Fact]
    public async Task TokenCleanupCheck_IsDegradedWhenLate()
    {
        var time = new FakeTimeProvider();
        var state = new TokenCleanupState();

        async Task<HealthStatus> StatusAsync(bool enabled) => (await CheckAsync(
            new TokenCleanupHealthCheck(
                state, Options.Create(new CleanupSettings { Enabled = enabled, IntervalHours = 24 }), time),
            HealthStatus.Degraded)).Status;

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(false));
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(true));

        state.MarkStarted(time.GetUtcNow().UtcDateTime);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(true));

        time.Advance(TimeSpan.FromHours(72));
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(true));

        state.RecordSuccess(time.GetUtcNow().UtcDateTime);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(true));

        time.Advance(TimeSpan.FromHours(72));
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(true));
    }

    [Theory]
    [InlineData("Development", "Log", "", HealthStatus.Healthy)]
    [InlineData("Production", "Log", "", HealthStatus.Degraded)]
    [InlineData("Production", "Smtp", "", HealthStatus.Degraded)]
    [InlineData("Production", "Smtp", "smtp.identityhub.test", HealthStatus.Healthy)]
    public async Task EmailCheck_IsDegradedWhenIncompleteOutsideDevelopment(
        string environment, string provider, string host, HealthStatus expected)
    {
        var settings = new EmailSettings { Provider = provider, Host = host, FromAddress = "noreply@identityhub.test" };
        var check = new EmailHealthCheck(
            Options.Create(settings), Mock.Of<IHostEnvironment>(item => item.EnvironmentName == environment));

        Assert.Equal(expected, (await CheckAsync(check, HealthStatus.Degraded)).Status);
    }

    [Fact]
    public async Task KeysCheck_WithoutAJwtKey_IsUnhealthy()
    {
        using var host = new AuditTestHost();
        var check = new KeysHealthCheck(Options.Create(new JwtSettings()), host.Services.GetRequiredService<OidcKeyStore>());

        Assert.Equal(HealthStatus.Unhealthy, (await CheckAsync(check, HealthStatus.Unhealthy)).Status);
    }

    [Fact]
    public async Task AuditCheck_WithABrokenChain_IsDegraded()
    {
        using var host = new AuditTestHost();
        var check = new AuditHealthCheck(host.Health, TimeProvider.System);
        await host.RecordAsync(2);
        Assert.Equal(HealthStatus.Healthy, (await CheckAsync(check, HealthStatus.Degraded)).Status);

        await host.TamperAsync("UPDATE AuditLogs SET Details = 'x' WHERE Sequence = 1");
        await host.VerifyAsync();

        Assert.Equal(HealthStatus.Degraded, (await CheckAsync(check, HealthStatus.Degraded)).Status);
    }

    [Fact]
    public async Task SlowOrFailingCheck_IsReportedWithoutTheException()
    {
        var slow = await CheckAsync(
            new DelegateCheck(async token =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return null;
            }),
            HealthStatus.Unhealthy);
        var failing = await CheckAsync(
            new DelegateCheck(_ => throw new InvalidOperationException("private path")), HealthStatus.Degraded);

        Assert.Equal((HealthStatus.Unhealthy, "The check timed out."), (slow.Status, slow.Description));
        Assert.Equal((HealthStatus.Degraded, "The check failed."), (failing.Status, failing.Description));
        Assert.Null(failing.Exception);
    }

    [Fact]
    public async Task Result_IsReusedForFiveSeconds()
    {
        var time = new ManualTimeProvider(DateTime.UtcNow);
        var checks = new CountingChecks();
        var reporter = new ReadinessReporter(checks, time);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => reporter.GetAsync(CancellationToken.None)));
        time.Advance(TimeSpan.FromSeconds(4.9));
        await reporter.GetAsync(CancellationToken.None);
        Assert.Equal(1, checks.Calls);

        time.Advance(TimeSpan.FromSeconds(0.2));
        await reporter.GetAsync(CancellationToken.None);
        Assert.Equal(2, checks.Calls);
    }

    [Fact]
    public async Task Details_AreOnlyForAdminsAndHaveNoSecrets()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var password = TestSecrets.NewPassword();

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", "member@example.test", null, password, Roles.User);
        }

        var member = await LoginAsync(client, "member@example.test", password);
        var admin = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(client, "/api/admin/health")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(client, "/api/admin/health", member)).Status);

        await BreakAsync(factory, "keys");
        var (status, body) = await GetAsync(client, "/api/admin/health", admin);
        Assert.Equal(HttpStatusCode.OK, status);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(
            ["database", "migrations", "keys", "storage", "email", "backup", "audit", "token-cleanup"],
            json.RootElement.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString()));

        Assert.DoesNotContain(factory.Services.GetRequiredService<IConfiguration>()["Jwt:Key"]!, body);
        Assert.DoesNotContain("Data Source", body);
        Assert.DoesNotContain("identityhub-api-", body);
    }

    [Theory]
    [InlineData("10.0.0.5", HttpStatusCode.OK)]
    [InlineData("203.0.113.9", HttpStatusCode.TemporaryRedirect)]
    public async Task ProbeOverHttp_IsAnsweredOnlyWhenATrustedProxyReportsHttps(string remote, HttpStatusCode expected)
    {
        using var factory = new ApiTestFactory(
            "Production", new() { ["ForwardedHeaders:KnownProxies:0"] = "10.0.0.5", ["https_port"] = "443" });
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri($"http://{factory.Host}"), AllowAutoRedirect = false });

        var (status, _) = await GetAsync(
            client, "/health/ready", null,
            (ApiTestFactory.RemoteIpHeader, remote), ("X-Forwarded-Proto", "https"), ("X-Forwarded-For", "198.51.100.20"));

        Assert.Equal(expected, status);
    }

    [Fact]
    public async Task ProbeWithAnotherHostName_IsRefusedByAllowedHosts()
    {
        using var factory = new ApiTestFactory("Production");
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://10.0.0.9"), AllowAutoRedirect = false });

        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(client, "/health/live")).Status);
    }

    private sealed class DelegateCheck(Func<CancellationToken, Task<string?>> check) : ReadinessCheck
    {
        protected override Task<string?> CheckAsync(CancellationToken cancellationToken) => check(cancellationToken);
    }

    private sealed class CountingChecks : HealthCheckService
    {
        private int calls;

        public int Calls => calls;

        public override async Task<HealthReport> CheckHealthAsync(
            Func<HealthCheckRegistration, bool>? predicate, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref calls);
            await Task.Delay(20, cancellationToken);

            return new HealthReport(new Dictionary<string, HealthReportEntry>(), TimeSpan.Zero);
        }
    }
}
