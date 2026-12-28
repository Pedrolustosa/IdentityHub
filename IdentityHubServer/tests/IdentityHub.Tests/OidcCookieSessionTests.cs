using System.Net;
using System.Security.Claims;
using System.Text.Json;
using IdentityHub.Api.Authentication;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Sessions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public sealed class OidcCookieSessionTests : IDisposable
{
    private const string Email = "oidc-cookie@example.test";
    private const string RedirectUri = "http://localhost:5173/cb";

    private static readonly string[] Scopes = ["openid", "profile"];

    private readonly string password = TestSecrets.NewPassword();
    private readonly SessionReads reads = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public OidcCookieSessionTests()
    {
        factory = new ApiTestFactory(
            overrides: new()
            {
                ["SeedAdmin:RequirePasswordChange"] = "false",
                ["Auth:RefreshTokenReuseGraceSeconds"] = "0"
            },
            configure: services =>
            {
                services.AddSingleton(reads);
                services.AddScoped<SessionStateReader>();
                services.AddScoped<ISessionStateReader, CountingReader>();
            });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private sealed record Device(string Access, string Refresh, string SessionId, string Cookie);

    private async Task<string> CreateUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IOidcClientService>().CreateAsync(
            new OidcClientData(
                "cookie-app", "Cookie App", OidcClientType.Public, OidcConsentType.Explicit, [RedirectUri], [], Scopes),
            null, CancellationToken.None);
        var created = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Cookie Owner", Email, null, password, Roles.User);

        return created.Value!.Id;
    }

    private async Task<Device> SignInAsync()
    {
        var (_, access, refresh) = await ApiTestFactory.SignInAsync(client, Email, password);
        using var session = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/oidc/session", null, access);
        Assert.Equal(HttpStatusCode.NoContent, session.StatusCode);
        var cookie = Assert.Single(ApiTestFactory.SetCookies(session)).Split(';')[0];
        using var consent = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/oidc/consents", new { clientId = "cookie-app", scopes = Scopes }, access);
        Assert.Equal(HttpStatusCode.NoContent, consent.StatusCode);
        var payload = JsonDocument.Parse(Base64UrlEncoder.Decode(access.Split('.')[1])).RootElement;

        return new Device(access, refresh, payload.GetProperty("sid").GetString()!, cookie);
    }

    private Task<HttpResponseMessage> AuthorizeAsync(string? cookie, string? prompt = null)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = "cookie-app",
            ["redirect_uri"] = RedirectUri,
            ["response_type"] = "code",
            ["scope"] = string.Join(' ', Scopes),
            ["state"] = "xyz",
            ["code_challenge"] = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            ["code_challenge_method"] = "S256"
        };

        if (prompt is not null)
        {
            parameters["prompt"] = prompt;
        }

        var url = QueryHelpers.AddQueryString("/connect/authorize", parameters);

        return cookie is null
            ? ApiTestFactory.SendAsync(client, HttpMethod.Get, url)
            : ApiTestFactory.SendAsync(client, HttpMethod.Get, url, null, null, ("Cookie", cookie));
    }

    private async Task AssertAcceptedAsync(string cookie)
    {
        using var response = await AuthorizeAsync(cookie);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith($"{RedirectUri}?", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.Contains("code=", response.Headers.Location.Query, StringComparison.Ordinal);
    }

    private async Task AssertRefusedLikeAMissingCookieAsync(string cookie)
    {
        foreach (var prompt in new[] { null, "none" })
        {
            using var missing = await AuthorizeAsync(null, prompt);
            using var refused = await AuthorizeAsync(cookie, prompt);

            Assert.Equal(await DescribeAsync(missing), await DescribeAsync(refused));
            Assert.DoesNotContain("code=", refused.Headers.Location!.Query, StringComparison.Ordinal);
            Assert.Contains(
                ApiTestFactory.SetCookies(refused),
                value => value.StartsWith($"{OidcSessionDefaults.Scheme}=;", StringComparison.Ordinal));
        }
    }

    private static async Task<(HttpStatusCode Status, string Location, string Body)> DescribeAsync(
        HttpResponseMessage response) =>
        (response.StatusCode, response.Headers.Location!.ToString(), await response.Content.ReadAsStringAsync());

    private async Task SendOkAsync(HttpMethod method, string url, string token, object? body = null)
    {
        using var response = await ApiTestFactory.SendAsync(client, method, url, body, token);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode}");
    }

    private string ForgeCookie(string userId, params (string Type, string Value)[] claims)
    {
        var options = factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(OidcSessionDefaults.Scheme);
        var identity = new ClaimsIdentity(
            [new Claim("sub", userId), .. claims.Select(claim => new Claim(claim.Type, claim.Value))],
            OidcSessionDefaults.Scheme);
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IssuedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1)
            },
            OidcSessionDefaults.Scheme);

        return $"{OidcSessionDefaults.Scheme}={options.TicketDataFormat.Protect(ticket)}";
    }

    [Fact]
    public async Task ActiveSession_IssuesCodes_WithOneReadPerUse_EvenAfterARenewal()
    {
        await CreateUserAsync();
        var device = await SignInAsync();

        for (var use = 0; use < 2; use++)
        {
            var before = reads.Count;
            await AssertAcceptedAsync(device.Cookie);
            Assert.Equal(before + 1, reads.Count);
        }

        using var renewed = await ApiTestFactory.RefreshAsync(client, device.Refresh);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        await AssertAcceptedAsync(device.Cookie);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EndingASession_RefusesItsCookieAndKeepsTheOthers(bool others)
    {
        await CreateUserAsync();
        var first = await SignInAsync();
        var second = await SignInAsync();
        await AssertAcceptedAsync(first.Cookie);

        await SendOkAsync(
            HttpMethod.Delete, others ? "/api/sessions/others" : $"/api/sessions/{first.SessionId}", second.Access);

        await AssertRefusedLikeAMissingCookieAsync(first.Cookie);
        await AssertAcceptedAsync(second.Cookie);
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("reuse")]
    [InlineData("expired")]
    [InlineData("password")]
    [InlineData("deactivated")]
    [InlineData("revoke_all")]
    [InlineData("two_factor_reset")]
    public async Task EndOfTheSession_RefusesTheCookie(string cause)
    {
        var userId = await CreateUserAsync();
        var device = await SignInAsync();
        await AssertAcceptedAsync(device.Cookie);
        var (_, admin, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        switch (cause)
        {
            case "logout":
                using (var logout = await ApiTestFactory.LogoutAsync(client, device.Refresh))
                {
                    Assert.True(logout.IsSuccessStatusCode);
                }

                break;
            case "reuse":
                using (var rotated = await ApiTestFactory.RefreshAsync(client, device.Refresh))
                using (var reused = await ApiTestFactory.RefreshAsync(client, device.Refresh))
                {
                    Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
                    Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
                }

                break;
            case "expired":
                await UpdateTokensAsync(device.SessionId);
                break;
            case "password":
                var newPassword = TestSecrets.NewPassword();
                await SendOkAsync(
                    HttpMethod.Post, "/api/auth/change-password", device.Access,
                    new { currentPassword = password, newPassword, confirmNewPassword = newPassword });
                break;
            case "deactivated":
                await SendOkAsync(HttpMethod.Patch, $"/api/users/{userId}/status", admin, new { isActive = false });
                break;
            case "revoke_all":
                await SendOkAsync(
                    HttpMethod.Post, "/api/admin/security/revoke-all-sessions", admin, new { keepCurrentSession = true });
                break;
            case "two_factor_reset":
                await EnableTwoFactorAsync(userId);
                await SendOkAsync(
                    HttpMethod.Delete, $"/api/users/{userId}/two-factor", admin, new { password = factory.AdminPassword });
                break;
        }

        await AssertRefusedLikeAMissingCookieAsync(device.Cookie);
    }

    [Fact]
    public async Task CookieWithoutAValidSession_IsRefused()
    {
        var userId = await CreateUserAsync();
        var device = await SignInAsync();
        var (_, admin, _) = await ApiTestFactory.SignInAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var foreignSession = JsonDocument.Parse(Base64UrlEncoder.Decode(admin.Split('.')[1])).RootElement
            .GetProperty("sid").GetString()!;

        await AssertAcceptedAsync(ForgeCookie(userId, ("tv", "0"), ("sid", device.SessionId)));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("tv", "0")));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("tv", "0"), ("sid", "not-a-session")));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("tv", "0"), ("sid", Guid.NewGuid().ToString())));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("tv", "0"), ("sid", foreignSession)));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("sid", device.SessionId)));
        await AssertRefusedLikeAMissingCookieAsync(ForgeCookie(userId, ("tv", "9"), ("sid", device.SessionId)));
    }

    [Fact]
    public async Task AccessTokenWithoutASession_CannotOpenTheProviderSession()
    {
        using var lenient = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["SessionValidation:Enabled"] = "false"
        });
        using var browser = lenient.CreateHttpsClient();
        var (_, access, _) = await ApiTestFactory.SignInAsync(browser, TestSecrets.AdminEmail, lenient.AdminPassword);
        var jwt = lenient.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var token = TestTokens.Forge(
            access, SecurityAlgorithms.HmacSha256, jwt.KeyId, jwt.Key, payload => payload.Remove("sid"));

        using var response = await ApiTestFactory.SendAsync(browser, HttpMethod.Post, "/api/oidc/session", null, token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(
            ErrorCodes.SessionNotAllowed, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Empty(ApiTestFactory.SetCookies(response));
    }

    [Theory]
    [InlineData(true, 3, true, true)]
    [InlineData(true, 3, false, false)]
    [InlineData(false, 3, true, false)]
    [InlineData(true, 4, true, false)]
    [InlineData(true, 2, true, false)]
    public async Task Validator_NeedsAnActiveAccountTheCurrentVersionAndAnActiveSession(
        bool isActive, int currentVersion, bool hasSession, bool expected)
    {
        var reader = new StubReader(() => new SessionState(isActive, currentVersion, hasSession));
        var validator = new OidcCookieValidator(reader, NullLogger<OidcCookieValidator>.Instance);

        Assert.Equal(expected, await validator.IsValidAsync("user-1", Guid.NewGuid(), 3, CancellationToken.None));
    }

    [Fact]
    public async Task Validator_WhenTheStateCannotBeRead_RefusesTheCookie()
    {
        var reader = new StubReader(() => throw new InvalidOperationException("fictitious failure"));
        var validator = new OidcCookieValidator(reader, NullLogger<OidcCookieValidator>.Instance);

        Assert.False(await validator.IsValidAsync("user-1", Guid.NewGuid(), 3, CancellationToken.None));
    }

    private async Task UpdateTokensAsync(string sessionId)
    {
        using var scope = factory.Services.CreateScope();
        var id = Guid.Parse(sessionId);
        var past = DateTime.UtcNow.AddMinutes(-1);
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens
            .Where(token => token.SessionId == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.ExpiresAt, past));
    }

    private async Task EnableTwoFactorAsync(string userId)
    {
        using var scope = factory.Services.CreateScope();
        Assert.NotNull(await scope.ServiceProvider.GetRequiredService<ITwoFactorService>().EnableTwoFactorAsync(userId));
    }

    private sealed class SessionReads
    {
        public int Count { get; set; }
    }

    private sealed class CountingReader(SessionStateReader inner, SessionReads reads) : ISessionStateReader
    {
        public Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken)
        {
            reads.Count++;

            return inner.ReadAsync(userId, sessionId, cancellationToken);
        }
    }

    private sealed class StubReader(Func<SessionState> read) : ISessionStateReader
    {
        public Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult(read());
    }
}
