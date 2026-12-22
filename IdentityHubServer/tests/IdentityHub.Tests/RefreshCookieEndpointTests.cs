using System.Net;
using IdentityHub.Api.Security;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public sealed class RefreshCookieEndpointTests : IDisposable
{
    private readonly CapturingLoggerProvider logs = new();
    private readonly CountingCookie.Counter reads = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public RefreshCookieEndpointTests()
    {
        factory = Create(logs, reads);
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private static ApiTestFactory Create(
        CapturingLoggerProvider? logs = null,
        CountingCookie.Counter? reads = null,
        Dictionary<string, string?>? overrides = null,
        Action<IServiceCollection>? configure = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Cors:Origins:0"] = "https://app.identityhub.test"
        };

        foreach (var (key, value) in overrides ?? [])
        {
            settings[key] = value;
        }

        return new ApiTestFactory(
            overrides: settings,
            configure: services =>
            {
                if (logs is not null)
                {
                    services.AddSingleton<ILoggerProvider>(logs);
                }

                if (reads is not null)
                {
                    services.RemoveAll<IRefreshCookie>();
                    services.AddSingleton<IRefreshCookie>(provider => new CountingCookie(
                        new RefreshCookie(provider.GetRequiredService<IOptions<RefreshCookieOptions>>()), reads));
                }

                configure?.Invoke(services);
            });
    }

    private Task<(System.Text.Json.JsonElement Body, string Access, string Refresh)> SignInAsync() =>
        ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

    private async Task<int> AuditCountAsync()
    {
        using var scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs.CountAsync();
    }

    private async Task<int> ActiveSessionsAsync()
    {
        using var scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens
            .CountAsync(token => token.RevokedAt == null);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        Assert.Single(ApiTestFactory.SetCookies(response), header =>
            header.StartsWith(RefreshCookieOptions.SecureName + "=", StringComparison.Ordinal));

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Login_SetsAHostOnlyHttpOnlySecureStrictCookieAndKeepsTheTokenOutOfTheBody()
    {
        using var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var header = SetCookie(login);
        var attributes = header.Split(';', StringSplitOptions.TrimEntries).Skip(1).ToList();
        var json = await login.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("httponly", attributes, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("secure", attributes, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", attributes, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", attributes, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(attributes, item => item.StartsWith("domain", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(attributes, item => item.StartsWith("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("no-store", login.Headers.CacheControl?.ToString());
        Assert.DoesNotContain("refreshToken", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ApiTestFactory.RefreshCookie(login)!, json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Login_CookieExpiresWithTheStoredRefreshToken()
    {
        using var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var expires = SetCookie(login).Split(';', StringSplitOptions.TrimEntries)
            .Single(item => item.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))["expires=".Length..];

        using var scope = factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens.SingleAsync();

        Assert.Equal(
            new DateTimeOffset(DateTime.SpecifyKind(stored.ExpiresAt, DateTimeKind.Utc)).ToString("R"),
            DateTimeOffset.Parse(expires, System.Globalization.CultureInfo.InvariantCulture).ToString("R"));
    }

    [Fact]
    public async Task Refresh_WithoutTheCookie_IsUnauthorizedWithoutAuditOrLockout()
    {
        var before = await AuditCountAsync();

        using var response = await ApiTestFactory.RefreshAsync(client, null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.RefreshTokenMissing);
        Assert.Equal(before, await AuditCountAsync());
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(
            client, TestSecrets.AdminEmail, factory.AdminPassword)).StatusCode);
    }

    [Fact]
    public async Task Refresh_WithAValidCookie_RotatesTheCookieAndReturnsOnlyTheAccessToken()
    {
        var (_, _, refresh) = await SignInAsync();

        using var renewed = await ApiTestFactory.RefreshAsync(client, refresh);
        var next = ApiTestFactory.RefreshCookie(renewed);
        var body = await ApiTestFactory.ReadAsync(renewed);

        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.False(string.IsNullOrEmpty(next));
        Assert.NotEqual(refresh, next);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("accessToken").GetString()));
        Assert.False(body.TryGetProperty("refreshToken", out _));
        Assert.Equal("no-store", renewed.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Refresh_ReusedWithinTheGraceWindow_IsAccepted()
    {
        var (_, _, refresh) = await SignInAsync();

        using var first = await ApiTestFactory.RefreshAsync(client, refresh);
        using var second = await ApiTestFactory.RefreshAsync(client, refresh);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.False(string.IsNullOrEmpty(ApiTestFactory.RefreshCookie(second)));
    }

    [Fact]
    public async Task Refresh_ReusedAfterTheGraceWindow_ClearsTheCookieAndRevokesTheSession()
    {
        using var strict = Create(overrides: new() { ["Auth:RefreshTokenReuseGraceSeconds"] = "0" });
        using var browser = strict.CreateHttpsClient();
        var (_, _, refresh) = await ApiTestFactory.SignInAsync(browser, TestSecrets.AdminEmail, strict.AdminPassword);

        using var rotated = await ApiTestFactory.RefreshAsync(browser, refresh);
        var successor = ApiTestFactory.RefreshCookie(rotated)!;
        using var reused = await ApiTestFactory.RefreshAsync(browser, refresh);

        await AssertProblemAsync(reused, HttpStatusCode.Unauthorized, ErrorCodes.RefreshTokenReused);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(reused));

        using var afterwards = await ApiTestFactory.RefreshAsync(browser, successor);
        Assert.Equal(HttpStatusCode.Unauthorized, afterwards.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(afterwards));
    }

    [Fact]
    public async Task Refresh_WithAnUnknownCookie_ClearsIt()
    {
        using var response = await ApiTestFactory.RefreshAsync(client, "not-a-real-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(response));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_ServerFailures_KeepTheCookie(bool throws)
    {
        using var failing = Create(configure: services =>
        {
            services.RemoveAll<ICommandHandler<RefreshTokenCommand, AuthTokens>>();
            services.AddScoped<ICommandHandler<RefreshTokenCommand, AuthTokens>>(_ => new FailingRefresh(throws));
        });
        using var browser = failing.CreateHttpsClient();

        using var response = await ApiTestFactory.RefreshAsync(browser, "some-session-cookie");

        Assert.Equal(
            throws ? HttpStatusCode.InternalServerError : HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(ApiTestFactory.SetCookies(response));
    }

    [Theory]
    [InlineData(null, null, null, CookieCsrfGuard.ClientHeaderRule)]
    [InlineData("other", null, null, CookieCsrfGuard.ClientHeaderRule)]
    [InlineData(CookieCsrfGuard.HeaderValue, "cross-site", null, CookieCsrfGuard.FetchSiteRule)]
    [InlineData(CookieCsrfGuard.HeaderValue, null, "https://evil.example", CookieCsrfGuard.OriginRule)]
    [InlineData(CookieCsrfGuard.HeaderValue, null, "null", CookieCsrfGuard.OriginRule)]
    [InlineData(CookieCsrfGuard.HeaderValue, "same-site", "https://app.identityhub.test.evil.example", CookieCsrfGuard.OriginRule)]
    public async Task Refresh_FailingACsrfRule_IsRejectedWithoutTouchingTheSession(
        string? marker, string? fetchSite, string? origin, string rule)
    {
        var (_, _, refresh) = await SignInAsync();
        var audits = await AuditCountAsync();
        var sessions = await ActiveSessionsAsync();
        var readsBefore = reads.Value;

        using var rejected = await ApiTestFactory.RefreshAsync(client, refresh, Headers(marker, fetchSite, origin));

        await AssertProblemAsync(rejected, HttpStatusCode.Forbidden, ErrorCodes.CsrfRejected);
        Assert.Empty(ApiTestFactory.SetCookies(rejected));
        Assert.Equal(readsBefore, reads.Value);
        Assert.Equal(audits, await AuditCountAsync());
        Assert.Equal(sessions, await ActiveSessionsAsync());
        Assert.Contains(logs.Logs, log => log.Message == $"{CookieCsrfGuard.RejectedEvent} rule={rule}");
        Assert.DoesNotContain(logs.Logs, log => log.Message.Contains(refresh, StringComparison.Ordinal));

        using var accepted = await ApiTestFactory.RefreshAsync(client, refresh);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("same-origin", "https://localhost")]
    [InlineData("same-site", "https://app.identityhub.test")]
    [InlineData("none", null)]
    public async Task Refresh_PassingTheCsrfRules_IsHandled(string? fetchSite, string? origin)
    {
        var (_, _, refresh) = await SignInAsync();

        using var response = await ApiTestFactory.RefreshAsync(
            client, refresh, Headers(CookieCsrfGuard.HeaderValue, fetchSite, origin));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Logout_FailingACsrfRule_KeepsTheSession()
    {
        var (_, _, refresh) = await SignInAsync();
        var audits = await AuditCountAsync();

        using var rejected = await ApiTestFactory.LogoutAsync(
            client, refresh, null, Headers(CookieCsrfGuard.HeaderValue, null, "https://evil.example"));

        await AssertProblemAsync(rejected, HttpStatusCode.Forbidden, ErrorCodes.CsrfRejected);
        Assert.Empty(ApiTestFactory.SetCookies(rejected));
        Assert.Equal(audits, await AuditCountAsync());
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.RefreshAsync(client, refresh)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithTheCookieAndNoAccessToken_EndsTheSessionAndClearsTheCookie()
    {
        var (_, _, refresh) = await SignInAsync();

        using var response = await ApiTestFactory.LogoutAsync(client, refresh);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(response));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(0, await ActiveSessionsAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await ApiTestFactory.RefreshAsync(client, refresh)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-real-token")]
    public async Task Logout_WithoutAValidCookie_StillSucceedsAndClearsIt(string? cookie)
    {
        var audits = await AuditCountAsync();

        using var response = await ApiTestFactory.LogoutAsync(client, cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(response));
        Assert.Equal(audits, await AuditCountAsync());
    }

    [Fact]
    public async Task Logout_IsDrivenByTheCookieNotByTheAccessToken()
    {
        var (_, access, refresh) = await SignInAsync();
        var audits = await AuditCountAsync();

        using var response = await ApiTestFactory.LogoutAsync(client, null, access);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(response));
        Assert.Equal(audits, await AuditCountAsync());
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.RefreshAsync(client, refresh)).StatusCode);
    }

    [Fact]
    public async Task Preflight_AllowsCredentialsTheClientHeaderAndIsCached()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/refresh-token");
        request.Headers.Add("Origin", "https://app.identityhub.test");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", CookieCsrfGuard.HeaderName.ToLowerInvariant());

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("https://app.identityhub.test", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        Assert.Contains(
            CookieCsrfGuard.HeaderName.ToLowerInvariant(),
            response.Headers.GetValues("Access-Control-Allow-Headers").Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("600", response.Headers.GetValues("Access-Control-Max-Age").Single());
    }

    [Fact]
    public async Task Preflight_FromAnUnknownOrigin_IsNotAllowed()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/auth/refresh-token");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", "POST");

        using var response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    private static (string Name, string Value)[] Headers(string? marker, string? fetchSite, string? origin)
    {
        var headers = new List<(string Name, string Value)> { (CookieCsrfGuard.HeaderName, marker ?? string.Empty) };

        if (fetchSite is not null)
        {
            headers.Add(("Sec-Fetch-Site", fetchSite));
        }

        if (origin is not null)
        {
            headers.Add(("Origin", origin));
        }

        return [.. headers];
    }

    private sealed class FailingRefresh(bool throws) : ICommandHandler<RefreshTokenCommand, AuthTokens>
    {
        public Task<Result<AuthTokens>> HandleAsync(RefreshTokenCommand command, CancellationToken cancellationToken) =>
            throws
                ? throw new InvalidOperationException("Simulated failure.")
                : Task.FromResult(Result<AuthTokens>.Failure(ErrorKind.Unavailable, "Simulated outage.", ErrorCodes.SessionValidationUnavailable));
    }

    public sealed class CountingCookie(IRefreshCookie inner, CountingCookie.Counter reads) : IRefreshCookie
    {
        public string? Read(HttpContext context)
        {
            Interlocked.Increment(ref reads.Value);

            return inner.Read(context);
        }

        public void Write(HttpContext context, string token, DateTime expiresAt) => inner.Write(context, token, expiresAt);

        public void Clear(HttpContext context) => inner.Clear(context);

        public sealed class Counter
        {
            public int Value;
        }
    }
}
