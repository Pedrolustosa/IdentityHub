using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public class OidcProviderTests
{
    private const string Password = "Oidc@12345";
    private const string Scopes = "openid profile email roles offline_access";

    [Fact]
    public async Task Discovery_ListsEndpointsAndOnlyAllowedGrants()
    {
        using var factory = new OidcTestFactory();
        using var client = factory.CreateBrowser();

        using var document = JsonDocument.Parse(await client.GetStringAsync("/.well-known/openid-configuration"));
        var root = document.RootElement;

        foreach (var endpoint in new[]
                 {
                     "authorization_endpoint", "token_endpoint", "userinfo_endpoint", "end_session_endpoint",
                     "introspection_endpoint", "revocation_endpoint", "jwks_uri"
                 })
        {
            Assert.True(root.TryGetProperty(endpoint, out _), endpoint);
        }

        var grants = root.GetProperty("grant_types_supported").EnumerateArray().Select(item => item.GetString()).ToList();
        Assert.Contains("authorization_code", grants);
        Assert.Contains("refresh_token", grants);
        Assert.DoesNotContain("implicit", grants);
        Assert.DoesNotContain("password", grants);
        Assert.DoesNotContain("client_credentials", grants);

        var responseTypes = root.GetProperty("response_types_supported").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(["code"], responseTypes);

        var methods = root.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(item => item.GetString());
        Assert.Equal(["S256"], methods);
    }

    [Fact]
    public async Task Jwks_ReturnsRsaKey()
    {
        using var factory = new OidcTestFactory();
        using var client = factory.CreateBrowser();

        var keys = await ReadKeysAsync(client);

        Assert.Contains(keys, key => key.Kty == "RSA" && !string.IsNullOrEmpty(key.Kid));
    }

    [Fact]
    public async Task Authorize_WithoutSession_RedirectsToLoginUi()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        using var client = factory.CreateBrowser();

        var response = await client.GetAsync(AuthorizeUrl(Challenge(NewVerifier())));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith($"{OidcTestFactory.LoginUiUrl}/oidc/authorize?", response.Headers.Location!.ToString());
        Assert.Contains("client_id=test-app", response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("state", "@evil.test/")]
    [InlineData("state", "//evil.test")]
    [InlineData("returnUrl", "https://evil.test/")]
    [InlineData("LoginUiUrl", "https://evil.test/")]
    [InlineData("x", "a\r\nLocation: https://evil.test/#&client_id=other")]
    [InlineData("@evil.test/", "\\\\evil.test")]
    public async Task Authorize_WithHostileParameters_AlwaysRedirectsToTheLoginUi(string key, string value)
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        using var client = factory.CreateBrowser();

        var url = AuthorizeUrl(Challenge(NewVerifier())).Replace("&state=xyz", string.Empty);
        url = $"{url}&{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = new Uri(Assert.Single(response.Headers.GetValues("Location")));
        var query = QueryHelpers.ParseQuery(location.Query);

        Assert.Equal($"{OidcTestFactory.LoginUiUrl}/oidc/authorize", location.GetLeftPart(UriPartial.Path));
        Assert.Empty(location.UserInfo);
        Assert.Empty(location.Fragment);
        Assert.Equal(value, Assert.Single(query[key]!));
        Assert.Equal("test-app", Assert.Single(query["client_id"]!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("plain")]
    public async Task Authorize_WithoutS256Challenge_ReturnsInvalidRequest(string? method)
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        using var client = factory.CreateBrowser();

        var url = method is null
            ? AuthorizeUrl(null)
            : QueryHelpers.AddQueryString(AuthorizeUrl(null), new Dictionary<string, string?>
            {
                ["code_challenge"] = NewVerifier(),
                ["code_challenge_method"] = method
            });

        var response = await client.GetAsync(url);

        var location = response.Headers.Location?.ToString() ?? string.Empty;
        Assert.Matches("error[=:]invalid_request", location + await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("code=", location);
    }

    [Fact]
    public async Task Authorize_WithUnregisteredRedirectUri_DoesNotRedirectToClient()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        using var client = factory.CreateBrowser();

        var response = await client.GetAsync(
            AuthorizeUrl(Challenge(NewVerifier()), redirectUri: "http://localhost:5173/evil"));

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task FullFlow_IssuesTokensAndRejectsWrongVerifier()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        await factory.CreateUserAsync("flow@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "flow@identityhub.dev");

        var verifier = NewVerifier();
        var code = await AuthorizeAsync(client, verifier);
        var tokens = await ExchangeAsync(client, code, verifier);

        Assert.Equal(HttpStatusCode.OK, tokens.StatusCode);
        Assert.True(tokens.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await tokens.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("id_token").GetString()));
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("access_token").GetString()));
        Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty("refresh_token").GetString()));

        var accessToken = json.RootElement.GetProperty("access_token").GetString()!;
        Assert.DoesNotContain("ih_security_stamp", DecodePayload(accessToken));
        Assert.DoesNotContain("ih_security_stamp", DecodePayload(json.RootElement.GetProperty("id_token").GetString()!));

        using var userInfoRequest = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        userInfoRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var userInfo = JsonDocument.Parse(await (await client.SendAsync(userInfoRequest)).Content.ReadAsStringAsync());
        Assert.Equal("flow@identityhub.dev", userInfo.RootElement.GetProperty("email").GetString());
        Assert.False(userInfo.RootElement.GetProperty("email_verified").GetBoolean());

        var secondCode = await AuthorizeAsync(client, NewVerifier());
        var rejected = await ExchangeAsync(client, secondCode, NewVerifier());

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Contains("invalid_grant", await rejected.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EmailVerified_FollowsTheConfirmedEmail()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("verified@identityhub.dev", Password);
        await factory.ConfirmEmailAsync(userId);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "verified@identityhub.dev");
        var verifier = NewVerifier();
        var code = await AuthorizeAsync(client, verifier);
        using var json = JsonDocument.Parse(await (await ExchangeAsync(client, code, verifier)).Content.ReadAsStringAsync());

        using var userInfoRequest = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        userInfoRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", json.RootElement.GetProperty("access_token").GetString());
        using var userInfo = JsonDocument.Parse(await (await client.SendAsync(userInfoRequest)).Content.ReadAsStringAsync());

        Assert.True(userInfo.RootElement.GetProperty("email_verified").GetBoolean());
        Assert.Contains("\"email_verified\":true", DecodePayload(json.RootElement.GetProperty("id_token").GetString()!));
    }

    [Theory]
    [InlineData(null, "access_denied")]
    [InlineData("none", "interaction_required")]
    public async Task Authorize_WithAPendingPasswordChange_IsRefused(string? prompt, string error)
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("pending@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "pending@identityhub.dev");
        await factory.RequirePasswordChangeAsync(userId);

        var url = AuthorizeUrl(Challenge(NewVerifier()));
        var response = await client.GetAsync(prompt is null ? url : QueryHelpers.AddQueryString(url, "prompt", prompt));

        var query = QueryHelpers.ParseQuery(response.Headers.Location!.Query);
        Assert.Equal(error, query["error"].ToString());
        Assert.Contains("Change your password in IdentityHub", query["error_description"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public async Task Refresh_ForDeactivatedUser_ReturnsInvalidGrant()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("refresh@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "refresh@identityhub.dev");

        var verifier = NewVerifier();
        var code = await AuthorizeAsync(client, verifier);
        using var json = JsonDocument.Parse(await (await ExchangeAsync(client, code, verifier)).Content.ReadAsStringAsync());
        var refreshToken = json.RootElement.GetProperty("refresh_token").GetString()!;

        await factory.SetActiveAsync(userId, false);

        var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = OidcTestFactory.ClientId
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_grant", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refresh_AfterTwoFactorSetupStarts_ReturnsInvalidGrant()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("refresh@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "refresh@identityhub.dev");

        var verifier = NewVerifier();
        var code = await AuthorizeAsync(client, verifier);
        using var json = JsonDocument.Parse(await (await ExchangeAsync(client, code, verifier)).Content.ReadAsStringAsync());
        var refreshToken = json.RootElement.GetProperty("refresh_token").GetString()!;

        using (var scope = factory.Services.CreateScope())
        {
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<ITwoFactorService>().ResetAuthenticatorAsync(userId));
        }

        var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = OidcTestFactory.ClientId
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("invalid_grant", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task KeyRotation_KeepsOldTokensValidAndSignsNewOnesWithTheNewKey()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        await factory.CreateUserAsync("rotation@identityhub.dev", Password);
        using var client = factory.CreateBrowser();
        await StartSessionAndConsentAsync(client, "rotation@identityhub.dev");
        var verifier = NewVerifier();
        var pendingVerifier = NewVerifier();
        var code = await AuthorizeAsync(client, verifier);
        var pendingCode = await AuthorizeAsync(client, pendingVerifier);
        using var before = JsonDocument.Parse(await (await ExchangeAsync(client, code, verifier)).Content.ReadAsStringAsync());
        var oldAccess = before.RootElement.GetProperty("access_token").GetString()!;
        var oldKid = Assert.Single(await ReadKeysAsync(client)).Kid;
        Assert.Equal(oldKid, ReadKid(oldAccess));

        using (var scope = factory.Services.CreateScope())
        {
            var rotated = await scope.ServiceProvider
                .GetRequiredService<ICommandHandler<RotateOidcKeysCommand, OidcKeysResponse>>()
                .HandleAsync(new RotateOidcKeysCommand(null, null, null), CancellationToken.None);
            Assert.True(rotated.IsSuccess);
        }

        var published = (await ReadKeysAsync(client)).Select(key => key.Kid).ToList();
        Assert.Equal(2, published.Count);
        Assert.Contains(oldKid, published);
        var newKid = published.Single(kid => kid != oldKid);

        using var userInfo = new HttpRequestMessage(HttpMethod.Get, "/connect/userinfo");
        userInfo.Headers.Authorization = new AuthenticationHeaderValue("Bearer", oldAccess);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(userInfo)).StatusCode);

        var refreshed = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = before.RootElement.GetProperty("refresh_token").GetString()!,
            ["client_id"] = OidcTestFactory.ClientId
        }));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        using var after = JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync());
        Assert.Equal(newKid, ReadKid(after.RootElement.GetProperty("access_token").GetString()!));
        Assert.Equal(newKid, ReadKid(after.RootElement.GetProperty("id_token").GetString()!));

        Assert.Equal(HttpStatusCode.OK, (await ExchangeAsync(client, pendingCode, pendingVerifier)).StatusCode);
        var freshVerifier = NewVerifier();
        var freshCode = await AuthorizeAsync(client, freshVerifier);
        Assert.Equal(HttpStatusCode.OK, (await ExchangeAsync(client, freshCode, freshVerifier)).StatusCode);
    }

    [Fact]
    public async Task Keys_PersistAcrossRestarts()
    {
        var keyDirectory = Path.Combine(Path.GetTempPath(), $"identityhub-keys-{Guid.NewGuid():N}");

        try
        {
            string firstKid;

            using (var first = new OidcTestFactory(keyDirectory))
            using (var client = first.CreateBrowser())
            {
                firstKid = (await ReadKeysAsync(client)).First().Kid;
            }

            using var second = new OidcTestFactory(keyDirectory);
            using var secondClient = second.CreateBrowser();

            Assert.Equal(firstKid, (await ReadKeysAsync(secondClient)).First().Kid);
        }
        finally
        {
            if (Directory.Exists(keyDirectory))
            {
                Directory.Delete(keyDirectory, recursive: true);
            }
        }
    }

    private static async Task StartSessionAndConsentAsync(HttpClient client, string email)
    {
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var accessToken = json.RootElement.GetProperty("auth").GetProperty("accessToken").GetString();

        using var session = new HttpRequestMessage(HttpMethod.Post, "/api/oidc/session");
        session.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(session)).StatusCode);

        using var consent = new HttpRequestMessage(HttpMethod.Post, "/api/oidc/consents")
        {
            Content = JsonContent.Create(new { clientId = OidcTestFactory.ClientId, scopes = Scopes.Split(' ') })
        };
        consent.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(consent)).StatusCode);
    }

    private static async Task<string> AuthorizeAsync(HttpClient client, string verifier)
    {
        var response = await client.GetAsync(AuthorizeUrl(Challenge(verifier)));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.StartsWith(OidcTestFactory.RedirectUri, location.ToString());

        var query = QueryHelpers.ParseQuery(location.Query);
        Assert.Equal("xyz", query["state"].ToString());
        return query["code"].ToString();
    }

    private static Task<HttpResponseMessage> ExchangeAsync(HttpClient client, string code, string verifier) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = OidcTestFactory.RedirectUri,
            ["client_id"] = OidcTestFactory.ClientId,
            ["code_verifier"] = verifier
        }));

    private static string AuthorizeUrl(string? challenge, string redirectUri = OidcTestFactory.RedirectUri)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = OidcTestFactory.ClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = Scopes,
            ["state"] = "xyz",
            ["nonce"] = "nonce-1"
        };

        if (challenge is not null)
        {
            parameters["code_challenge"] = challenge;
            parameters["code_challenge_method"] = "S256";
        }

        return QueryHelpers.AddQueryString("/connect/authorize", parameters);
    }

    private static string NewVerifier() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string Challenge(string verifier) =>
        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static string ReadKid(string jwt) => new JsonWebToken(jwt).Kid;

    private static string DecodePayload(string jwt) =>
        Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(jwt.Split('.')[1]));

    private static async Task<IReadOnlyList<(string Kty, string Kid)>> ReadKeysAsync(HttpClient client)
    {
        using var document = JsonDocument.Parse(await client.GetStringAsync("/.well-known/jwks"));

        return document.RootElement.GetProperty("keys").EnumerateArray()
            .Select(key => (key.GetProperty("kty").GetString()!, key.GetProperty("kid").GetString()!))
            .ToList();
    }
}
