using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace IdentityHub.Tests;

public class SecurityHeadersTests
{
    private static readonly string[] RequiredHeaders =
    [
        "X-Content-Type-Options",
        "Referrer-Policy",
        "X-Frame-Options",
        "Content-Security-Policy",
        "Permissions-Policy"
    ];

    [Fact]
    public async Task AuthenticatedResponse_IncludesSecurityHeadersOnce()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("auth").GetProperty("accessToken").GetString()!;

        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", token: token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSecurityHeaders(response);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal(
            "default-src 'none'; frame-ancestors 'none'",
            response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.False(response.Headers.Contains("Cross-Origin-Resource-Policy"));
        Assert.True(response.Headers.Contains("X-Correlation-Id"));
    }

    [Fact]
    public async Task AnonymousAndErrorResponses_IncludeSecurityHeaders()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        using var anonymous = await client.GetAsync("/api/auth/registration-roles");
        Assert.Equal(HttpStatusCode.OK, anonymous.StatusCode);
        AssertSecurityHeaders(anonymous);

        using var unauthorized = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        AssertSecurityHeaders(unauthorized);
    }

    [Fact]
    public async Task HealthEndpoints_IncludeSecurityHeaders()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        AssertSecurityHeaders(live);

        using var ready = await client.GetAsync("/health/ready");
        Assert.True(ready.IsSuccessStatusCode || ready.StatusCode == HttpStatusCode.ServiceUnavailable);
        AssertSecurityHeaders(ready);
    }

    [Fact]
    public async Task DevelopmentSwagger_SkipsRestrictiveCsp()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        using var response = await client.GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.False(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task ProductionResponses_KeepCsp_AndSwaggerIsUnavailable()
    {
        using var factory = new ApiTestFactory("Production");
        using var client = factory.CreateHttpsClient();

        using var swagger = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.NotFound, swagger.StatusCode);
        AssertSecurityHeaders(swagger);

        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        AssertSecurityHeaders(live);
    }

    [Fact]
    public async Task AvatarResponse_HasSecurityHeadersWithoutCrossOriginResourcePolicy()
    {
        using var factory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["RateLimiting:avatar:PermitLimit"] = "10000",
        });
        using var client = factory.CreateHttpsClient();
        var login = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        login.EnsureSuccessStatusCode();
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.GetProperty("auth").GetProperty("accessToken").GetString()!;
        var userId = body.GetProperty("auth").GetProperty("user").GetProperty("id").GetString()!;

        using var upload = new MultipartFormDataContent();
        var png = new ByteArrayContent([.. AvatarValidatorTests.Png, 1, 2, 3, 4]);
        png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        upload.Add(png, "file", "avatar.png");

        using var put = new HttpRequestMessage(HttpMethod.Put, "/api/users/me/avatar") { Content = upload };
        put.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var putResponse = await client.SendAsync(put);
        putResponse.EnsureSuccessStatusCode();

        using var avatar = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, $"/api/users/{userId}/avatar", token: token);
        Assert.Equal(HttpStatusCode.OK, avatar.StatusCode);
        AssertSecurityHeaders(avatar);
        Assert.False(avatar.Headers.Contains("Cross-Origin-Resource-Policy"));
        Assert.Equal("image/png", avatar.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ExistingCorrelationHeader_IsNotDuplicated()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        using var response = await ApiTestFactory.SendAsync(
            client,
            HttpMethod.Get,
            "/health/live",
            headers: ("X-Correlation-Id", "test-correlation-id-1"));

        Assert.Equal(["test-correlation-id-1"], response.Headers.GetValues("X-Correlation-Id"));
        Assert.Single(response.Headers.GetValues("X-Content-Type-Options"));
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        foreach (var header in RequiredHeaders)
        {
            Assert.True(response.Headers.Contains(header), $"Missing {header}");
            Assert.Single(response.Headers.GetValues(header));
        }
    }
}
