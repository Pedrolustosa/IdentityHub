using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public class LoginLockoutTests
{
    private const string WrongPassword = "Wrong-Password-1";
    private const string Attacker = "203.0.113.10";
    private const string Owner = "198.51.100.20";

    private static Task<HttpResponseMessage> LoginFromAsync(HttpClient client, string origin, string email, string password) =>
        ApiTestFactory.LoginAsync(client, email, password, (ApiTestFactory.RemoteIpHeader, origin));

    private static async Task FailFiveTimesAsync(HttpClient client, string origin, string email)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await LoginFromAsync(client, origin, email, WrongPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await ApiTestFactory.ReadAsync(response)).TryGetProperty("code", out var code) ? code.GetString() : null;

    private static async Task<string> NormalizedBodyAsync(HttpResponseMessage response)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        body.Remove("traceId");
        body.Remove("correlationId");
        return body.ToJsonString();
    }

    [Fact]
    public async Task FiveWrongPasswords_BlockOnlyThatOrigin_AndTheOwnerStillSignsInFromAnother()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        await FailFiveTimesAsync(client, Attacker, TestSecrets.AdminEmail);

        using var blocked = await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("login_temporarily_blocked", await CodeAsync(blocked));
        Assert.InRange(blocked.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 60);

        using var owner = await LoginFromAsync(client, Owner, TestSecrets.AdminEmail, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, owner.StatusCode);

        using var stillBlocked = await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.TooManyRequests, stillBlocked.StatusCode);
    }

    [Fact]
    public async Task BlockedAnswers_AreTheSameForRealAndUnknownIdentifiers()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        const string ghost = "ghost@identityhub.test";

        await FailFiveTimesAsync(client, Attacker, TestSecrets.AdminEmail);
        await FailFiveTimesAsync(client, Attacker, ghost);

        using var real = await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, factory.AdminPassword);
        using var unknown = await LoginFromAsync(client, Attacker, ghost, WrongPassword);

        Assert.Equal(HttpStatusCode.TooManyRequests, real.StatusCode);
        Assert.Equal(real.StatusCode, unknown.StatusCode);
        Assert.Equal(await NormalizedBodyAsync(real), await NormalizedBodyAsync(unknown));
        Assert.Equal(
            Math.Round(real.Headers.RetryAfter!.Delta!.Value.TotalSeconds / 10),
            Math.Round(unknown.Headers.RetryAfter!.Delta!.Value.TotalSeconds / 10));
    }

    [Fact]
    public async Task Ipv6Addresses_ShareTheBlockOnlyInsideTheSamePrefix()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        await FailFiveTimesAsync(client, "2001:db8:1:2::10", TestSecrets.AdminEmail);

        using var samePrefix = await LoginFromAsync(client, "2001:db8:1:2:ffff::99", TestSecrets.AdminEmail, factory.AdminPassword);
        using var otherPrefix = await LoginFromAsync(client, "2001:db8:1:3::10", TestSecrets.AdminEmail, factory.AdminPassword);

        Assert.Equal(HttpStatusCode.TooManyRequests, samePrefix.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherPrefix.StatusCode);
    }

    [Fact]
    public async Task WrongPasswords_NeverReactivateADeactivatedAccount()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        const string email = "inactive@identityhub.test";
        var password = TestSecrets.NewPassword();
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            userId = (await identity.CreateUserAsync("Inactive", email, null, password, "User")).Value!.Id;
            await identity.SetActiveAsync(userId, false);
        }

        await FailFiveTimesAsync(client, Attacker, email);
        using var deactivated = await LoginFromAsync(client, Owner, email, password);

        Assert.Equal(HttpStatusCode.Forbidden, deactivated.StatusCode);
        Assert.Equal("account_deactivated", await CodeAsync(deactivated));
        using var check = factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<IIdentityService>().IsActiveAsync(userId));
    }

    [Fact]
    public async Task Block_IsCountedAndAuditedOnceAndLoginsCarryTheirFinalResult()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var telemetry = new MetricCollector(factory.Services.GetRequiredService<IMeterFactory>());

        await FailFiveTimesAsync(client, Attacker, TestSecrets.AdminEmail);
        (await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, factory.AdminPassword)).Dispose();
        (await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, WrongPassword)).Dispose();

        telemetry.Single(MetricNames.Lockouts);
        Assert.Equal(
            ["invalid_credentials", "invalid_credentials", "invalid_credentials", "invalid_credentials",
                "invalid_credentials", "locked", "locked"],
            telemetry.Of(MetricNames.Logins).Select(item => item.Tag(MetricNames.ResultTag)).ToList());

        using var scope = factory.Services.CreateScope();
        var blocks = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.Action == AuditAction.LoginBlocked)
            .ToListAsync();
        var entry = Assert.Single(blocks);
        Assert.Null(entry.ActorEmail);
        Assert.Null(entry.ActorUserId);
        Assert.DoesNotContain(TestSecrets.AdminEmail, JsonSerializer.Serialize(entry), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ThrottleRowsAndLogs_HoldNoIdentifierOrAddress()
    {
        using var logs = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(configure: services => services.AddSingleton<ILoggerProvider>(logs));
        using var client = factory.CreateHttpsClient();

        await FailFiveTimesAsync(client, Attacker, TestSecrets.AdminEmail);
        (await LoginFromAsync(client, Attacker, TestSecrets.AdminEmail, factory.AdminPassword)).Dispose();

        using var scope = factory.Services.CreateScope();
        var rows = JsonSerializer.Serialize(
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().LoginThrottles.AsNoTracking().ToListAsync());
        var throttleLogs = string.Join('\n', logs.Logs
            .Where(log => log.Category.Contains("Throttle", StringComparison.OrdinalIgnoreCase)
                || log.Message.Contains("login_temporarily_blocked", StringComparison.Ordinal))
            .Select(log => log.Message));

        foreach (var secret in new[] { TestSecrets.AdminEmail, Attacker, factory.AdminPassword, WrongPassword })
        {
            Assert.DoesNotContain(secret, rows, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(secret, throttleLogs, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(logs.Logs, log => log.Message.Contains(factory.AdminPassword, StringComparison.Ordinal));
    }
}
