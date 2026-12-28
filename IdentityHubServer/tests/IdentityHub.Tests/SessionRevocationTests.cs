using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public sealed class SessionRevocationTests : IDisposable
{
    private const string MemberEmail = "member@example.test";
    private const string Me = "/api/users/me";

    private readonly string password = TestSecrets.NewPassword();
    private readonly SwitchableReader.State readerState = new();
    private readonly CapturingLoggerProvider logs = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public SessionRevocationTests()
    {
        factory = new ApiTestFactory(
            overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" },
            configure: services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);
                var inner = services.Single(item => item.ServiceType == typeof(ISessionStateReader)).ImplementationType!;
                services.AddScoped(inner);
                services.RemoveAll<ISessionStateReader>();
                services.AddScoped<ISessionStateReader>(provider =>
                    new SwitchableReader((ISessionStateReader)provider.GetRequiredService(inner), readerState));
            });
        client = factory.CreateHttpsClient();
    }

    private IReadOnlyList<string> Messages => logs.Logs.Select(log => log.Message).ToList();

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private sealed record Tokens(string Access, string Refresh)
    {
        public string Claim(string type) =>
            new JwtSecurityTokenHandler().ReadJwtToken(Access).Claims.Single(claim => claim.Type == type).Value;
    }

    private static async Task<Tokens> ReadTokensAsync(HttpResponseMessage response, bool nested)
    {
        var body = await ApiTestFactory.ReadAsync(response);
        var auth = nested ? body.GetProperty("auth") : body;

        return new(auth.GetProperty("accessToken").GetString()!, ApiTestFactory.RefreshCookie(response)!);
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, object? body = null) =>
        ApiTestFactory.SendAsync(client, method, url, body, token);

    private async Task SucceedAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        using var response = await SendAsync(method, url, token, body);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {await response.Content.ReadAsStringAsync()}");
    }

    private async Task<Tokens> LoginAsync(string email = MemberEmail, string? secret = null)
    {
        using var response = await ApiTestFactory.LoginAsync(client, email, secret ?? password);

        return await ReadTokensAsync(response, nested: true);
    }

    private Task<Tokens> AdminAsync() => LoginAsync(TestSecrets.AdminEmail, factory.AdminPassword);

    private Task<HttpResponseMessage> RefreshAsync(Tokens tokens) => ApiTestFactory.RefreshAsync(client, tokens.Refresh);

    private async Task LogoutAsync(string token, string refresh)
    {
        using var response = await ApiTestFactory.LogoutAsync(client, refresh, token);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<Tokens> RenewAsync(Tokens tokens)
    {
        using var response = await RefreshAsync(tokens);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ReadTokensAsync(response, nested: false);
    }

    private async Task<string> CreateUserAsync(string email = MemberEmail)
    {
        using var scope = factory.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Member", email, null, password, Roles.User)).Value!.Id;
    }

    private async Task<string> CreateRoleAsync(Tokens admin, string name)
    {
        using var response = await SendAsync(
            HttpMethod.Post, "/api/roles", admin.Access,
            new { name, description = (string?)null, isRequestable = false, maxGrantHours = (int?)null });

        return (await ApiTestFactory.ReadAsync(response)).GetProperty("id").GetString()!;
    }

    private Task SetPermissionsAsync(Tokens admin, string roleId, params string[] permissions) =>
        SucceedAsync(HttpMethod.Put, $"/api/roles/{roleId}/permissions", admin.Access, new { permissions });

    private async Task AcceptedAsync(Tokens tokens, string url = Me)
    {
        using var response = await SendAsync(HttpMethod.Get, url, tokens.Access);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task RejectedAsync(string token, string code)
    {
        using var response = await SendAsync(HttpMethod.Get, Me, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer error=\"invalid_token\"", response.Headers.WwwAuthenticate.ToString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Logout_RejectsTheSameAccessTokenRightAway()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        await AcceptedAsync(tokens);

        await LogoutAsync(tokens.Access, tokens.Refresh);

        await RejectedAsync(tokens.Access, "session_revoked");
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithARotatedRefreshToken_StillEndsTheSession()
    {
        await CreateUserAsync();
        var old = await LoginAsync();
        var current = await RenewAsync(old);

        await LogoutAsync(current.Access, old.Refresh);

        await RejectedAsync(current.Access, "session_revoked");
    }

    private Task<HttpResponseMessage> RevokeAllAsync(Tokens tokens, object? body = null) =>
        SendAsync(HttpMethod.Post, "/api/admin/security/revoke-all-sessions", tokens.Access, body);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokeAll_EndsEverySessionExceptTheOneThatIsKept(bool keepsCurrent)
    {
        await CreateUserAsync();
        await CreateUserAsync("other@example.test");
        var member = await LoginAsync();
        var other = await LoginAsync("other@example.test");
        var otherAdminSession = await AdminAsync();
        var admin = await AdminAsync();
        await AcceptedAsync(member);
        await AcceptedAsync(other);

        async Task<Dictionary<string, int>> VersionsAsync()
        {
            using var scope = factory.Services.CreateScope();

            return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .ToDictionaryAsync(user => user.Id, user => user.TokenVersion);
        }

        var before = await VersionsAsync();
        using var response = await RevokeAllAsync(admin, new { keepCurrentSession = keepsCurrent });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        foreach (var tokens in new[] { member, other, otherAdminSession })
        {
            await RejectedAsync(tokens.Access, "token_outdated");
            Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(tokens)).StatusCode);
        }

        Assert.Equal(before.ToDictionary(item => item.Key, item => item.Value + 1), await VersionsAsync());

        await RejectedAsync(admin.Access, "token_outdated");

        if (keepsCurrent)
        {
            await AcceptedAsync(await RenewAsync(admin));
        }
        else
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(admin)).StatusCode);
        }

        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(keepsCurrent ? 1 : 0, await context.RefreshTokens.CountAsync(token => token.RevokedAt == null));
        var log = await context.AuditLogs.SingleAsync(log => log.Action == AuditAction.AllSessionsRevoked);
        Assert.Equal(
            (admin.Claim("sub"), keepsCurrent ? "current session kept" : "current session included", true),
            (log.ActorUserId, log.Details, log.Succeeded));
    }

    [Fact]
    public async Task RevokeAll_RequiresAdminKeepsTheSessionByDefaultAndIsLimited()
    {
        await CreateUserAsync();
        var member = await LoginAsync();
        using var anonymous = await SendAsync(HttpMethod.Post, "/api/admin/security/revoke-all-sessions", null, new { });
        using var forbidden = await RevokeAllAsync(member, new { });

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await AcceptedAsync(member);

        var admin = await AdminAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await RevokeAllAsync(admin, new { })).StatusCode);
        admin = await RenewAsync(admin);

        using var limited = await RevokeAllAsync(admin, new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.InRange(limited.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 60, 600);
    }

    [Fact]
    public async Task RevokingAnotherSession_RejectsOnlyThatSession()
    {
        await CreateUserAsync();
        var first = await LoginAsync();
        var second = await LoginAsync();
        var third = await LoginAsync();
        await AcceptedAsync(second);
        await AcceptedAsync(third);

        await SucceedAsync(HttpMethod.Delete, $"/api/sessions/{second.Claim("sid")}", first.Access);

        await RejectedAsync(second.Access, "session_revoked");
        await AcceptedAsync(first);
        await AcceptedAsync(third);

        await SucceedAsync(HttpMethod.Delete, "/api/sessions/others", first.Access);

        await RejectedAsync(third.Access, "session_revoked");
        await AcceptedAsync(first);
    }

    [Fact]
    public async Task DeactivatingAUser_RejectsTheTokenAndTheRefresh()
    {
        var userId = await CreateUserAsync();
        var admin = await AdminAsync();
        var member = await LoginAsync();
        await AcceptedAsync(member);

        await SucceedAsync(HttpMethod.Patch, $"/api/users/{userId}/status", admin.Access, new { isActive = false });

        await RejectedAsync(member.Access, "session_revoked");
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(member)).StatusCode);

        await SucceedAsync(HttpMethod.Patch, $"/api/users/{userId}/status", admin.Access, new { isActive = true });

        Assert.Equal("2", (await LoginAsync()).Claim("tv"));
        await RejectedAsync(member.Access, "token_outdated");
    }

    [Fact]
    public async Task ChangingThePassword_OutdatesTheOldTokensAndRefusesTheirRefresh()
    {
        await CreateUserAsync();
        var first = await LoginAsync();
        var second = await LoginAsync();
        await AcceptedAsync(second);
        var next = TestSecrets.NewPassword();

        await SucceedAsync(
            HttpMethod.Post, "/api/auth/change-password", first.Access,
            new { currentPassword = password, newPassword = next, confirmNewPassword = next });

        await RejectedAsync(first.Access, "token_outdated");
        await RejectedAsync(second.Access, "token_outdated");
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second)).StatusCode);

        var renewed = await LoginAsync(secret: next);
        Assert.Equal("0", first.Claim("tv"));
        Assert.Equal("1", renewed.Claim("tv"));
        await AcceptedAsync(renewed);
    }

    [Fact]
    public async Task EndingTheOidcSession_WorksWithARejectedTokenButStartingOneDoesNot()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        await LogoutAsync(tokens.Access, tokens.Refresh);

        using var started = await SendAsync(HttpMethod.Post, "/api/oidc/session", tokens.Access);
        using var ended = await SendAsync(HttpMethod.Delete, "/api/oidc/session", tokens.Access);

        Assert.Equal(HttpStatusCode.Unauthorized, started.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        Assert.Contains(ended.Headers.GetValues("Set-Cookie"), cookie => cookie.Contains("IdentityHub.Idp=;"));
    }

    [Fact]
    public async Task ProfileUpdate_WithPasswordFields_DoesNotChangeThePasswordOrSessions()
    {
        await CreateUserAsync();
        var first = await LoginAsync();
        var second = await LoginAsync();
        await AcceptedAsync(second);

        await SucceedAsync(
            HttpMethod.Put, Me, first.Access,
            new { fullName = "Member", currentPassword = password, newPassword = TestSecrets.NewPassword() });

        await AcceptedAsync(first);
        await AcceptedAsync(second);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(second)).StatusCode);
        await AcceptedAsync(await LoginAsync());
    }

    [Fact]
    public async Task ChangingTheRolesOfAUser_RenewsThePermissionsOnRefresh()
    {
        var userId = await CreateUserAsync();
        var admin = await AdminAsync();
        await SetPermissionsAsync(admin, await CreateRoleAsync(admin, "Support"), "users.read");
        var member = await LoginAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(HttpMethod.Get, "/api/users", member.Access)).StatusCode);

        await SucceedAsync(HttpMethod.Post, $"/api/users/{userId}/roles", admin.Access, new { role = "Support" });

        await RejectedAsync(member.Access, "token_outdated");
        var promoted = await RenewAsync(member);
        await AcceptedAsync(promoted, "/api/users");

        await SucceedAsync(HttpMethod.Delete, $"/api/users/{userId}/roles/Support", admin.Access);

        await RejectedAsync(promoted.Access, "token_outdated");
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await SendAsync(HttpMethod.Get, "/api/users", (await RenewAsync(promoted)).Access)).StatusCode);
    }

    [Fact]
    public async Task ChangingARole_AffectsItsMembersAndNobodyElse()
    {
        var userId = await CreateUserAsync();
        await CreateUserAsync("other@example.test");
        var admin = await AdminAsync();
        var roleId = await CreateRoleAsync(admin, "Support");
        await SucceedAsync(HttpMethod.Post, $"/api/users/{userId}/roles", admin.Access, new { role = "Support" });
        var member = await LoginAsync();
        var other = await LoginAsync("other@example.test");

        await SetPermissionsAsync(admin, roleId, "users.read");

        await RejectedAsync(member.Access, "token_outdated");
        await AcceptedAsync(other);
        member = await RenewAsync(member);

        async Task UpdateAsync(string name, string description) => await SucceedAsync(
            HttpMethod.Put, $"/api/roles/{roleId}", admin.Access,
            new { name, description, isRequestable = false, maxGrantHours = (int?)null });

        await UpdateAsync("Support", "Only the description");
        await AcceptedAsync(member);
        await UpdateAsync("Helpdesk", "Renamed");

        await RejectedAsync(member.Access, "token_outdated");
        await AcceptedAsync(await RenewAsync(member), "/api/users");
        await AcceptedAsync(other);
        await AcceptedAsync(admin);
    }

    [Fact]
    public async Task TokenInTheOldFormat_IsOutdatedAndRenewable()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        var jwt = factory.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(tokens.Access).Claims
            .Where(claim => claim.Type is not ("tv" or "exp" or "iss" or "aud"));
        var legacy = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            jwt.Issuer, jwt.Audience, claims, expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)) { KeyId = jwt.KeyId },
                SecurityAlgorithms.HmacSha256)));

        await RejectedAsync(legacy, "token_outdated");
        await AcceptedAsync(await RenewAsync(tokens));
    }

    [Fact]
    public async Task ReaderFailure_IsUnavailableInsteadOfUnauthorized()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        readerState.Fails = true;

        using (var response = await SendAsync(HttpMethod.Get, Me, tokens.Access))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(
                "session_validation_unavailable",
                (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
        }

        readerState.Fails = false;
        await AcceptedAsync(tokens);
        Assert.Contains(Messages, message => message.Contains("SESSION_VALIDATION_FAILED"));
    }

    [Fact]
    public async Task AnonymousRoutesAndApiKeys_DoNotUseTheValidator()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        using var created = await SendAsync(
            HttpMethod.Post, "/api/api-keys", tokens.Access, new { name = "Build", scope = "ReadOnly", expiresInDays = 30 });
        var key = (await ApiTestFactory.ReadAsync(created)).GetProperty("key").GetString()!;
        readerState.Fails = true;
        var calls = readerState.Calls;

        await SucceedAsync(HttpMethod.Get, "/api/auth/registration-roles", tokens.Access);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(tokens)).StatusCode);
        using var byKey = await ApiTestFactory.SendAsync(client, HttpMethod.Get, Me, headers: ("X-Api-Key", key));

        Assert.Equal(HttpStatusCode.OK, byKey.StatusCode);
        Assert.Equal(calls, readerState.Calls);
    }

    [Fact]
    public async Task RepeatedRequests_ReadTheStateOnce()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();

        for (var index = 0; index < 20; index++)
        {
            await AcceptedAsync(tokens);
        }

        Assert.Equal(1, readerState.Calls);
    }

    [Fact]
    public async Task Rejection_IsLoggedAndAuditedOncePerSessionWithoutCredentials()
    {
        await CreateUserAsync();
        var tokens = await LoginAsync();
        await LogoutAsync(tokens.Access, tokens.Refresh);

        for (var index = 0; index < 3; index++)
        {
            await RejectedAsync(tokens.Access, "session_revoked");
        }

        using var scope = factory.Services.CreateScope();
        var rejection = Assert.Single(await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.Action == AuditAction.TokenRejected).ToListAsync());
        var rejectionLogs = Messages.Where(message => message.Contains("ACCESS_TOKEN_REJECTED")).ToList();

        Assert.False(rejection.Succeeded);
        Assert.Equal($"session_revoked: session {tokens.Claim("sid")[..8]}", rejection.Details);
        Assert.Equal(3, rejectionLogs.Count);
        Assert.DoesNotContain(
            Messages,
            message => message.Contains(tokens.Access) || message.Contains(tokens.Refresh) || message.Contains(tokens.Claim("sid")));
    }

    private sealed class SwitchableReader(ISessionStateReader inner, SwitchableReader.State state) : ISessionStateReader
    {
        public Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken)
        {
            state.Calls++;

            return state.Fails
                ? throw new InvalidOperationException("fictitious failure")
                : inner.ReadAsync(userId, sessionId, cancellationToken);
        }

        public sealed class State
        {
            public int Calls { get; set; }
            public bool Fails { get; set; }
        }
    }
}
