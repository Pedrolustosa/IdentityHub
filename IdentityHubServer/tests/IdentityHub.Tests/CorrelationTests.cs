using System.IdentityModel.Tokens.Jwt;
using System.Net;
using IdentityHub.Api.Observability;
using IdentityHub.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public sealed class CorrelationTests : IDisposable
{
    private const string Header = CorrelationIdMiddleware.HeaderName;
    private readonly CapturingLoggerProvider logs = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public CorrelationTests()
    {
        factory = new ApiTestFactory(
            overrides: new()
            {
                ["SeedAdmin:RequirePasswordChange"] = "false",
                ["RateLimiting:PasswordReset:PermitLimit"] = "1"
            },
            configure: services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);
                services.RemoveAll<IDashboardReader>();
                services.AddScoped<IDashboardReader>(_ => throw new InvalidOperationException("fictitious failure"));
            });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<string> AdminAsync() =>
        (await ApiTestFactory.ReadAsync(
            await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    private List<CapturedLog> RequestLogs() =>
        logs.Logs.Where(log => log.Message.StartsWith("HTTP_REQUEST")).ToList();

    [Theory]
    [InlineData("abc-123_X.9", true)]
    [InlineData("a b", false)]
    [InlineData("a/b", false)]
    [InlineData("<script>", false)]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345", false)]
    [InlineData(null, false)]
    public async Task CorrelationId_IsPreservedOnlyWhenValid(string? received, bool isKept)
    {
        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/users/me", null, null, received is null ? [] : [(Header, received)]);
        var returned = response.Headers.GetValues(Header).Single();

        Assert.Equal(isKept, returned == received);
        Assert.True(isKept || Guid.TryParse(returned, out _));
        Assert.Contains(RequestLogs(), log => log.Message.EndsWith($"correlationId={returned}"));
        Assert.True(isKept || received is null || logs.Logs.All(log => !log.Message.Contains(received)));
    }

    [Fact]
    public async Task ProblemDetails_HaveTheCorrelationIdForEveryKindOfError()
    {
        var admin = await AdminAsync();
        var ghost = new { email = "ghost@example.test" };
        await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", ghost);

        foreach (var (expected, method, url, body, token) in new (HttpStatusCode, HttpMethod, string, object?, string?)[]
                 {
                     (HttpStatusCode.BadRequest, HttpMethod.Post, "/api/auth/login", new { }, null),
                     (HttpStatusCode.Unauthorized, HttpMethod.Post, "/api/auth/login",
                         new { email = "ghost@example.test", password = "Wrong-123" }, null),
                     (HttpStatusCode.NotFound, HttpMethod.Get, "/api/users/unknown/avatar", null, admin),
                     (HttpStatusCode.TooManyRequests, HttpMethod.Post, "/api/auth/forgot-password", ghost, null),
                     (HttpStatusCode.InternalServerError, HttpMethod.Get, "/api/admin/dashboard", null, admin)
                 })
        {
            var id = Guid.NewGuid().ToString();
            using var response = await ApiTestFactory.SendAsync(client, method, url, body, token, (Header, id));

            Assert.Equal((url, expected), (url, response.StatusCode));
            Assert.Equal(id, response.Headers.GetValues(Header).Single());
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(id, (await ApiTestFactory.ReadAsync(response)).GetProperty("correlationId").GetString());
        }
    }

    [Fact]
    public async Task LogsOfARequest_ShareTheCorrelationAndTheUser()
    {
        var admin = await AdminAsync();
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(admin).Claims.ToList();
        var userId = claims.Single(claim => claim.Type == "sub").Value;
        var sessionId = claims.Single(claim => claim.Type == "sid").Value;
        var id = Guid.NewGuid().ToString();

        await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", null, admin, (Header, id));

        var related = logs.Logs.Where(log => id.Equals(log.Scopes.GetValueOrDefault("CorrelationId"))).ToList();
        Assert.Contains(
            related,
            log => userId.Equals(log.Scopes.GetValueOrDefault("UserId"))
                && sessionId[..8].Equals(log.Scopes.GetValueOrDefault("SessionId"))
                && log.Scopes.GetValueOrDefault("TraceId") is string { Length: 32 });
        Assert.DoesNotContain(related, log => log.Scopes.Values.Contains(sessionId));
    }

    [Fact]
    public async Task RequestLog_HasTheRouteAndTheLevelButNoUserInput()
    {
        var admin = await AdminAsync();
        var marker = $"marker{Guid.NewGuid():N}";
        var before = RequestLogs().Count;

        await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, $"/api/users/{marker}/avatar?search={marker}", null, admin, ("X-Custom", marker));
        await ApiTestFactory.SendAsync(client, HttpMethod.Get, $"/{marker}?token={marker}");
        await ApiTestFactory.SendAsync(client, HttpMethod.Get, $"/api/users/me?token={marker}", null, admin);
        await ApiTestFactory.SendAsync(client, HttpMethod.Get, $"/api/admin/dashboard?token={marker}", null, admin);
        await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/health/live");
        await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/health/ready");

        var written = RequestLogs().Skip(before).ToList();
        Assert.Equal(
            [LogLevel.Warning, LogLevel.Warning, LogLevel.Information, LogLevel.Error], written.Select(log => log.Level));
        Assert.StartsWith("HTTP_REQUEST method=GET route=api/users/{id}/avatar status=404 durationMs=", written[0].Message);
        Assert.Contains("route=(unmatched) status=404", written[1].Message);
        Assert.Contains("route=api/users/me status=200", written[2].Message);
        Assert.Contains("route=api/admin/dashboard status=500", written[3].Message);
        Assert.DoesNotContain(written, log => log.Message.Contains(marker));
        Assert.DoesNotContain(
            logs.Logs, log => log.Message.Contains(admin) || log.Message.Contains(factory.AdminPassword));
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public void ConsoleFormat_IsJsonWithScopesOutsideDevelopment(string environment, bool isJson)
    {
        using var other = new ApiTestFactory(environment);
        using var otherClient = other.CreateHttpsClient();
        var console = other.Services.GetRequiredService<IOptionsMonitor<ConsoleLoggerOptions>>().CurrentValue;
        var json = other.Services.GetRequiredService<IOptionsMonitor<JsonConsoleFormatterOptions>>().CurrentValue;

        Assert.Equal(isJson, console.FormatterName == ConsoleFormatterNames.Json);
        Assert.Equal(isJson, json is { IncludeScopes: true, UseUtcTimestamp: true });
    }

    [Fact]
    public async Task Production_WritesNoUserInputInMessagesOrScopes()
    {
        var captured = new CapturingLoggerProvider();
        using var production = new ApiTestFactory(
            "Production", configure: services => services.AddSingleton<ILoggerProvider>(captured));
        using var productionClient = production.CreateHttpsClient();
        var marker = $"marker{Guid.NewGuid():N}";

        await ApiTestFactory.LoginAsync(productionClient, $"{marker}@example.test", marker);
        await ApiTestFactory.SendAsync(productionClient, HttpMethod.Get, $"/api/users/{marker}?token={marker}");

        Assert.Contains(captured.Logs, log => log.Message == "BACKUP_DISABLED" && log.Level == LogLevel.Warning);
        Assert.Contains(captured.Logs, log => log.Message.StartsWith("HTTP_REQUEST"));
        Assert.Equal([], captured.Logs
            .Where(log => log.Message.Contains(marker) || log.Scopes.Values.Any(value => $"{value}".Contains(marker)))
            .Select(log => string.Join(' ', log.Scopes.Where(i => $"{i.Value}".Contains(marker)))));
        Assert.DoesNotContain(captured.Logs, log => log.Category == "Microsoft.EntityFrameworkCore.Database.Command");
    }
}
