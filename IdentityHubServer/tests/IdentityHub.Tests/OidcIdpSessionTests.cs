using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public class OidcIdpSessionTests
{
    private const string Password = "Oidc@12345";
    private const string Scopes = "openid profile email roles offline_access";

    [Fact]
    public async Task PromptNone_WorksWithValidIdpCookie()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        await factory.CreateUserAsync("idp@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "idp@identityhub.dev");

        var response = await client.GetAsync(AuthorizeUrl(prompt: "none"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("code=", response.Headers.Location!.Query);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("role")]
    [InlineData("deactivate")]
    public async Task TokenVersionBump_MakesPromptNoneReturnLoginRequired(string eventKind)
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("bump@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        var access = await StartSessionAndConsentAsync(client, "bump@identityhub.dev");

        if (eventKind == "password")
        {
            var next = TestSecrets.NewPassword();
            using var change = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
            {
                Content = JsonContent.Create(new { currentPassword = Password, newPassword = next, confirmNewPassword = next })
            };
            change.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(change)).StatusCode);
        }
        else if (eventKind == "role")
        {
            using var scope = factory.Services.CreateScope();
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            var versions = scope.ServiceProvider.GetRequiredService<ITokenVersionService>();
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionInvalidator>();
            await identity.AddToRoleAsync(userId, Roles.Admin);
            await versions.IncrementForUserAsync(userId, CancellationToken.None);
            sessions.InvalidateUser(userId);
        }
        else
        {
            using var scope = factory.Services.CreateScope();
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            var versions = scope.ServiceProvider.GetRequiredService<ITokenVersionService>();
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionInvalidator>();
            var oidc = scope.ServiceProvider.GetRequiredService<IOidcSessionRevoker>();
            await identity.SetActiveAsync(userId, false);
            await versions.IncrementForUserAsync(userId, CancellationToken.None);
            sessions.InvalidateUser(userId);
            await oidc.RevokeUserAsync(userId, CancellationToken.None);
        }

        var response = await client.GetAsync(AuthorizeUrl(prompt: "none"));
        var query = QueryHelpers.ParseQuery(response.Headers.Location!.Query);

        Assert.Equal("login_required", query["error"].ToString());
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie => cookie.Contains("IdentityHub.Idp=;"));
    }

    [Fact]
    public async Task CookieWithoutTokenVersion_IsRejected()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        var userId = await factory.CreateUserAsync("legacy@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        await StartSessionAndConsentAsync(client, "legacy@identityhub.dev");

        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await context.Users.Where(user => user.Id == userId)
                .ExecuteUpdateAsync(update => update.SetProperty(user => user.TokenVersion, 99));
            scope.ServiceProvider.GetRequiredService<ISessionInvalidator>().InvalidateUser(userId);
        }

        var response = await client.GetAsync(AuthorizeUrl(prompt: "none"));
        var query = QueryHelpers.ParseQuery(response.Headers.Location!.Query);

        Assert.Equal("login_required", query["error"].ToString());
    }

    [Fact]
    public async Task PasswordChange_RevokesAppRefreshToken()
    {
        using var factory = new OidcTestFactory();
        await factory.CreatePublicClientAsync();
        await factory.CreateUserAsync("apps@identityhub.dev", Password);
        using var client = factory.CreateBrowser();

        var access = await StartSessionAndConsentAsync(client, "apps@identityhub.dev");
        var verifier = NewVerifier();
        var code = await AuthorizeCodeAsync(client, verifier);
        using var tokens = JsonDocument.Parse(await (await ExchangeAsync(client, code, verifier)).Content.ReadAsStringAsync());
        var refresh = tokens.RootElement.GetProperty("refresh_token").GetString()!;

        var next = TestSecrets.NewPassword();
        using var change = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
        {
            Content = JsonContent.Create(new { currentPassword = Password, newPassword = next, confirmNewPassword = next })
        };
        change.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(change)).StatusCode);

        var refreshed = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refresh,
            ["client_id"] = OidcTestFactory.ClientId
        }));
        using var body = JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, refreshed.StatusCode);
        Assert.Equal("invalid_grant", body.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Revoker_SwallowsManagerFailures()
    {
        var tokens = new Moq.Mock<OpenIddict.Abstractions.IOpenIddictTokenManager>();
        var authorizations = new Moq.Mock<OpenIddict.Abstractions.IOpenIddictAuthorizationManager>();
        var store = new Moq.Mock<IUserStore<ApplicationUser>>();
        var users = new Moq.Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        var logger = new Moq.Mock<Microsoft.Extensions.Logging.ILogger<Infrastructure.Oidc.OpenIddictSessionRevoker>>();

        tokens.Setup(manager => manager.RevokeBySubjectAsync("user-1", Moq.It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("boom"));

        await new Infrastructure.Oidc.OpenIddictSessionRevoker(
            tokens.Object, authorizations.Object, users.Object, logger.Object)
            .RevokeUserAsync("user-1", CancellationToken.None);

        logger.Verify(
            item => item.Log(
                Microsoft.Extensions.Logging.LogLevel.Error,
                Moq.It.IsAny<Microsoft.Extensions.Logging.EventId>(),
                Moq.It.Is<Moq.It.IsAnyType>((state, _) => state != null && state.ToString()!.Contains("OIDC_SESSION_REVOKE_FAILED")),
                Moq.It.IsAny<Exception?>(),
                Moq.It.IsAny<Func<Moq.It.IsAnyType, Exception?, string>>()),
            Moq.Times.Once);
    }

    private static async Task<string> StartSessionAndConsentAsync(HttpClient client, string email)
    {
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        var accessToken = json.RootElement.GetProperty("auth").GetProperty("accessToken").GetString()!;

        using var session = new HttpRequestMessage(HttpMethod.Post, "/api/oidc/session");
        session.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(session)).StatusCode);

        using var consent = new HttpRequestMessage(HttpMethod.Post, "/api/oidc/consents")
        {
            Content = JsonContent.Create(new { clientId = OidcTestFactory.ClientId, scopes = Scopes.Split(' ') })
        };
        consent.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(consent)).StatusCode);

        return accessToken;
    }

    private static async Task<string> AuthorizeCodeAsync(HttpClient client, string verifier)
    {
        var response = await client.GetAsync(AuthorizeUrl(Challenge(verifier)));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return QueryHelpers.ParseQuery(response.Headers.Location!.Query)["code"].ToString();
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

    private static string AuthorizeUrl(string? challenge = null, string? prompt = null)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = OidcTestFactory.ClientId,
            ["redirect_uri"] = OidcTestFactory.RedirectUri,
            ["response_type"] = "code",
            ["scope"] = Scopes,
            ["state"] = "xyz",
            ["nonce"] = "nonce-1",
            ["code_challenge"] = challenge ?? Challenge(NewVerifier()),
            ["code_challenge_method"] = "S256"
        };

        if (prompt is not null)
        {
            parameters["prompt"] = prompt;
        }

        return QueryHelpers.AddQueryString("/connect/authorize", parameters);
    }

    private static string NewVerifier() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static string Challenge(string verifier) =>
        Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
}
