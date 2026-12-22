using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Handler;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public class UnknownAccountAuditTests
{
    private const string WrongPassword = "Wrong-Password-1";
    private const string SecretAlphabet = "ghjkmnpqrstvwxyz";
    private const int Limit = 5;

    private static string Origin(int prefix, int host = 1) => $"2001:db8:{prefix:x}:1::{host:x}";

    private static Task<HttpResponseMessage> LoginFromAsync(HttpClient client, string origin, string identifier, string password) =>
        ApiTestFactory.LoginAsync(client, identifier, password, (ApiTestFactory.RemoteIpHeader, origin));

    private static string NewSecret(Random random) =>
        new(Enumerable.Range(0, 12).Select(_ => SecretAlphabet[random.Next(SecretAlphabet.Length)]).ToArray());

    private static async Task<List<AuditLog>> AuditAsync(ApiTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.AsNoTracking().ToListAsync();
    }

    private static async Task<bool> ChainVerifiedAsync(ApiTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IAuditIntegrityVerifier>().VerifyAsync(CancellationToken.None))
            .Verified;
    }

    private static bool IsFlood(AuditLog log) =>
        log.Action == AuditAction.LoginBlocked && log.Details == LoginCommandHandler.FloodDetectedDetails;

    private static bool IsUnknownFailure(AuditLog log) => log.Action == AuditAction.LoginFailed && log.ActorUserId is null;

    private static async Task<string> NormalizedBodyAsync(HttpResponseMessage response)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        body.Remove("traceId");
        body.Remove("correlationId");
        return body.ToJsonString();
    }

    [Fact]
    public async Task RandomIdentifiersFromManyPrefixes_AreMaskedBoundedAndKeepTheChain()
    {
        using var logs = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(configure: services => services.AddSingleton<ILoggerProvider>(logs));
        using var client = factory.CreateHttpsClient();
        using var telemetry = new MetricCollector(factory.Services.GetRequiredService<IMeterFactory>());
        var random = new Random(600);
        var secrets = new List<string>();

        for (var attempt = 0; attempt < 600; attempt++)
        {
            var secret = NewSecret(random);
            secrets.Add(secret);
            var identifier = attempt % 3 == 0 ? $"Pw {secret}@2024!" : $"{secret}@example.test";

            using var response = await LoginFromAsync(client, Origin(attempt % 200, attempt), identifier, WrongPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var audit = await AuditAsync(factory);
        var failures = audit.Where(log => log.Action is AuditAction.LoginFailed or AuditAction.LoginBlocked).ToList();
        var stored = JsonSerializer.Serialize(audit);
        var logged = string.Join('\n', logs.Logs.Select(log => log.Message));
        var measured = JsonSerializer.Serialize(telemetry.All.Select(item => item.Tags));

        Assert.InRange(failures.Count, 1, 200 * (Limit + 1));
        Assert.All(failures.Where(IsUnknownFailure), log => Assert.Matches(@"^(\*\*\*|[g-z]\*\*\*@example\.test)$", log.ActorEmail));

        foreach (var secret in secrets)
        {
            for (var start = 1; start + 5 <= secret.Length; start++)
            {
                var piece = secret.Substring(start, 5);
                Assert.DoesNotContain(piece, stored, StringComparison.Ordinal);
                Assert.DoesNotContain(piece, logged, StringComparison.Ordinal);
                Assert.DoesNotContain(piece, measured, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain("2001:db8", measured, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(logs.Logs, log => log.Category.StartsWith("IdentityHub", StringComparison.Ordinal)
            && log.Message.Contains("2001:db8", StringComparison.OrdinalIgnoreCase));
        Assert.True(await ChainVerifiedAsync(factory));

        using var scope = factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AppDbContext>().LoginThrottles.CountAsync()
            <= new LoginThrottleOptions().MaxEntries);
    }

    [Fact]
    public async Task FloodFromOneOrigin_IsAuditedOncePerWindowAndTheCycleRestarts()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        using var logs = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(configure: services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(time);
        });
        using var client = factory.CreateHttpsClient();
        using var telemetry = new MetricCollector(factory.Services.GetRequiredService<IMeterFactory>());
        var attacker = Origin(0x77);
        var neighbour = Origin(0x78);

        for (var attempt = 0; attempt < 12; attempt++)
        {
            (await LoginFromAsync(client, attacker, $"first-{attempt}@example.test", WrongPassword)).Dispose();
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await LoginFromAsync(client, neighbour, $"near-{attempt}@example.test", WrongPassword)).Dispose();
        }

        using var unknown = await LoginFromAsync(client, attacker, "late@example.test", WrongPassword);
        using var existing = await LoginFromAsync(client, attacker, TestSecrets.AdminEmail, WrongPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(unknown.StatusCode, existing.StatusCode);
        Assert.Equal(await NormalizedBodyAsync(existing), await NormalizedBodyAsync(unknown));

        var audit = await AuditAsync(factory);
        Assert.Equal(Limit + 3, audit.Count(IsUnknownFailure));
        Assert.Single(audit, IsFlood);
        Assert.Single(audit, log => log.Action == AuditAction.LoginFailed && log.ActorUserId is not null);

        time.Advance(new LoginThrottleOptions().Window + TimeSpan.FromSeconds(1));

        for (var attempt = 0; attempt < 7; attempt++)
        {
            (await LoginFromAsync(client, attacker, $"second-{attempt}@example.test", WrongPassword)).Dispose();
        }

        audit = await AuditAsync(factory);
        var floods = audit.Where(IsFlood).ToList();
        Assert.Equal((2 * Limit) + 3, audit.Count(IsUnknownFailure));
        Assert.Equal(2, floods.Count);
        Assert.All(floods, flood =>
        {
            Assert.Null(flood.ActorEmail);
            Assert.Null(flood.ActorUserId);
        });
        Assert.Equal(
            (12 + 1 - Limit) + (7 - Limit),
            telemetry.Of(MetricNames.UnknownAccountAuditSuppressed).Sum(item => item.Value));

        var warnings = logs.Logs.Where(log => log.Message.StartsWith("LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, warnings.Count);
        Assert.All(warnings, warning =>
        {
            Assert.DoesNotContain("2001", warning.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("example.test", warning.Message, StringComparison.Ordinal);
        });
        Assert.All(audit.Where(IsUnknownFailure), log => Assert.Equal(EmailMask.Mask(log.ActorEmail), log.ActorEmail));
        Assert.True(await ChainVerifiedAsync(factory));
    }
}
