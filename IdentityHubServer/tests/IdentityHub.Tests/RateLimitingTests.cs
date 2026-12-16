using System.Net;
using System.Net.Http.Json;

namespace IdentityHub.Tests;

public class RateLimitingTests
{
    private static Dictionary<string, string?> Limit(string policy, int permits) =>
        new() { [$"RateLimiting:{policy}:PermitLimit"] = permits.ToString() };

    private static async Task AssertRejectedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal("rate_limited", (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("Register", "/api/auth/register")]
    [InlineData("Login", "/api/auth/login")]
    [InlineData("RefreshToken", "/api/auth/refresh-token")]
    public async Task AuthEndpoints_RejectTheRequestAfterTheLimit(string policy, string url)
    {
        using var factory = new ApiTestFactory(overrides: Limit(policy, 2));
        using var client = factory.CreateHttpsClient();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            Assert.NotEqual(
                HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync(url, new { refreshToken = "unknown" })).StatusCode);
        }

        await AssertRejectedAsync(await client.PostAsJsonAsync(url, new { refreshToken = "unknown" }));
    }

    [Fact]
    public async Task ChangePassword_IsLimitedPerUser()
    {
        using var factory = new ApiTestFactory(overrides: Limit("ChangePassword", 1));
        using var client = factory.CreateHttpsClient();
        var login = await ApiTestFactory.ReadAsync(
            await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword));
        var token = login.GetProperty("auth").GetProperty("accessToken").GetString();

        Task<HttpResponseMessage> Change(string ip) => ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password", new { }, token, (ApiTestFactory.RemoteIpHeader, ip));

        Assert.Equal(HttpStatusCode.BadRequest, (await Change("203.0.113.1")).StatusCode);
        await AssertRejectedAsync(await Change("203.0.113.2"));
    }

    [Fact]
    public async Task AnonymousRequests_AreLimitedGloballyPerIp()
    {
        using var factory = new ApiTestFactory(overrides: Limit("GlobalAnonymous", 2));
        using var client = factory.CreateHttpsClient();

        Task<HttpResponseMessage> Get(string ip) => ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/auth/registration-roles", null, null, (ApiTestFactory.RemoteIpHeader, ip));

        Assert.Equal(HttpStatusCode.OK, (await Get("203.0.113.1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get("203.0.113.1")).StatusCode);
        await AssertRejectedAsync(await Get("203.0.113.1"));
        Assert.Equal(HttpStatusCode.OK, (await Get("203.0.113.2")).StatusCode);
    }

    [Fact]
    public async Task Disabled_NeverRejects()
    {
        var overrides = Limit("Login", 1);
        overrides["RateLimiting:Enabled"] = "false";
        using var factory = new ApiTestFactory(overrides: overrides);
        using var client = factory.CreateHttpsClient();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            Assert.NotEqual(
                HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/auth/login", new { })).StatusCode);
        }
    }

    [Fact]
    public async Task RejectedRequest_ExposesRetryAfterToTheBrowser()
    {
        var overrides = Limit("Login", 1);
        overrides["Cors:Origins:0"] = "http://localhost:4200";
        using var factory = new ApiTestFactory(overrides: overrides);
        using var client = factory.CreateHttpsClient();

        Task<HttpResponseMessage> Login() => ApiTestFactory.LoginAsync(
            client, "ghost@identityhub.test", "Wrong-1", ("Origin", "http://localhost:4200"));

        await Login();
        var rejected = await Login();

        await AssertRejectedAsync(rejected);
        Assert.Equal(
            "Retry-After,X-Correlation-Id", rejected.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    [Theory]
    [InlineData(null, "127.0.0.1", true)]
    [InlineData("10.0.0.5", "10.0.0.5", false)]
    [InlineData("10.0.0.5", "127.0.0.1", true)]
    public async Task ForwardedFor_InProduction_IsUsedOnlyFromAKnownProxy(string? proxy, string remote, bool ignored)
    {
        var overrides = Limit("Login", 1);

        if (proxy is not null)
        {
            overrides["ForwardedHeaders:KnownProxies:0"] = proxy;
        }

        using var factory = new ApiTestFactory("Production", overrides);
        using var client = factory.CreateHttpsClient();

        Task<HttpResponseMessage> Login(string forwardedFor) => ApiTestFactory.LoginAsync(
            client, "ghost@identityhub.test", "Wrong-1",
            (ApiTestFactory.RemoteIpHeader, remote), ("X-Forwarded-For", forwardedFor));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Login("198.51.100.1")).StatusCode);
        Assert.Equal(
            ignored ? HttpStatusCode.TooManyRequests : HttpStatusCode.Unauthorized, (await Login("198.51.100.2")).StatusCode);
    }
}
