using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class AuditEndpointTests : IDisposable
{
    private const string UserEmail = "member@example.test";
    private readonly ConcurrentQueue<AuditEntry> bestEffort = new();
    private readonly string userPassword = TestSecrets.NewPassword();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public AuditEndpointTests()
    {
        factory = new ApiTestFactory(
            overrides: new()
            {
                ["SeedAdmin:RequirePasswordChange"] = "false",
                ["Auth:RefreshTokenReuseGraceSeconds"] = "0"
            },
            configure: services =>
            {
                services.AddScoped<AuditService>();
                services.AddScoped<IAuditService>(provider =>
                    new RecordingAuditService(provider.GetRequiredService<AuditService>(), bestEffort));
            });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<JsonElement> SendAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        using var response = await ApiTestFactory.SendAsync(client, method, url, body, token);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {(int)response.StatusCode} {content}");

        return content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone();
    }

    private async Task<JsonElement> LoginAsync(string email, string password) =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, password))).GetProperty("auth");

    private async Task<string> AdminTokenAsync() =>
        (await LoginAsync(TestSecrets.AdminEmail, factory.AdminPassword)).GetProperty("accessToken").GetString()!;

    private async Task<string> RenewAsync(string token)
    {
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToList();
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .FindByIdAsync(claims.Single(claim => claim.Type == "sub").Value);

        return scope.ServiceProvider.GetRequiredService<ITokenService>()
            .CreateAccessToken(user!, Guid.Parse(claims.Single(claim => claim.Type == "sid").Value)).Token;
    }

    private async Task<string> CreateUserAsync(string email = UserEmail)
    {
        using var scope = factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Member", email, null, userPassword, Roles.User);

        return created.Value!.Id;
    }

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    internal static string Totp(string sharedKey, int stepOffset = 0) =>
        Totp(sharedKey, DateTimeOffset.UtcNow.AddSeconds(30 * stepOffset));

    internal static string Totp(string sharedKey, DateTimeOffset moment)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(
            sharedKey.Replace(" ", "").Select(item => Convert.ToString(alphabet.IndexOf(item), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8)
            .Select(index => Convert.ToByte(bits.Substring(index * 8, 8), 2))
            .ToArray();
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, moment.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(key, counter);
        var value = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(hash[^1] & 0xf)) & 0x7fffffff;

        return (value % 1_000_000).ToString("D6");
    }

    [Fact]
    public async Task StatusAndVerify_RequireTheRightPermission()
    {
        await CreateUserAsync();
        var admin = await AdminTokenAsync();

        async Task<(HttpStatusCode Status, HttpStatusCode Verify)> ProbeAsync(string? token) => (
            (await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/audit-logs/status", token: token)).StatusCode,
            (await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/audit-logs/verify", token: token)).StatusCode);

        async Task<string> TokenWithAsync(string role, string permission)
        {
            var email = $"{role.ToLowerInvariant()}@example.test";
            var userId = await CreateUserAsync(email);
            var created = await SendAsync(HttpMethod.Post, "/api/roles", admin, new { name = role });
            await SendAsync(
                HttpMethod.Put, $"/api/roles/{created.GetProperty("id").GetString()}/permissions", admin,
                new { permissions = new[] { permission } });
            await SendAsync(HttpMethod.Post, $"/api/users/{userId}/roles", admin, new { role });

            return (await LoginAsync(email, userPassword)).GetProperty("accessToken").GetString()!;
        }

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), await ProbeAsync(null));
        Assert.Equal(
            (HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            await ProbeAsync((await LoginAsync(UserEmail, userPassword)).GetProperty("accessToken").GetString()));
        Assert.Equal(
            (HttpStatusCode.OK, HttpStatusCode.Forbidden),
            await ProbeAsync(await TokenWithAsync("Reader", Permissions.AuditRead)));
        Assert.Equal(
            (HttpStatusCode.Forbidden, HttpStatusCode.OK),
            await ProbeAsync(await TokenWithAsync("Verifier", Permissions.AuditVerify)));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), await ProbeAsync(admin));
    }

    [Fact]
    public async Task Verify_UpdatesTheStatusAndIsLimitedPerUser()
    {
        var admin = await AdminTokenAsync();

        var before = await SendAsync(HttpMethod.Get, "/api/audit-logs/status", admin);
        Assert.Equal(0, before.GetProperty("writeFailures").GetInt64());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("integrity").GetProperty("verified").ValueKind);

        var verification = await SendAsync(HttpMethod.Post, "/api/audit-logs/verify", admin);
        Assert.True(verification.GetProperty("verified").GetBoolean());
        Assert.True(verification.GetProperty("checked").GetInt64() >= 2);
        Assert.Equal(JsonValueKind.Null, verification.GetProperty("firstBrokenSequence").ValueKind);
        Assert.Equal(JsonValueKind.Null, verification.GetProperty("reason").ValueKind);

        var integrity = (await SendAsync(HttpMethod.Get, "/api/audit-logs/status", admin)).GetProperty("integrity");
        Assert.True(integrity.GetProperty("verified").GetBoolean());
        Assert.EndsWith("Z", integrity.GetProperty("lastVerifiedAtUtc").GetString());

        await SendAsync(HttpMethod.Post, "/api/audit-logs/verify", admin);
        var limited = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/audit-logs/verify", token: admin);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("rate_limited", (await ApiTestFactory.ReadAsync(limited)).GetProperty("code").GetString());

        var list = await SendAsync(HttpMethod.Get, "/api/audit-logs?action=AuditVerified", admin);
        var item = list.GetProperty("items")[0];
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(64, item.GetProperty("hash").GetString()!.Length);
        Assert.True(item.GetProperty("sequence").GetInt64() > 0);
    }

    [Fact]
    public async Task CriticalOperation_WhenTheAuditFails_Returns503AndChangesNothing()
    {
        var admin = await AdminTokenAsync();
        var newPassword = TestSecrets.NewPassword();
        await QueryAsync(context => context.Database.ExecuteSqlRawAsync(AuditTestHost.BlockInserts));

        foreach (var (method, url, body) in new (HttpMethod, string, object)[]
                 {
                     (HttpMethod.Post, "/api/roles", new { name = "Support" }),
                     (HttpMethod.Post, "/api/api-keys", new { name = "CI pipeline" }),
                     (HttpMethod.Post, "/api/admin/security/revoke-all-sessions", new { keepCurrentSession = true }),
                     (HttpMethod.Post, "/api/auth/change-password",
                         new { currentPassword = factory.AdminPassword, newPassword, confirmNewPassword = newPassword })
                 })
        {
            using var response = await ApiTestFactory.SendAsync(client, method, url, body, admin);
            var content = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("audit_unavailable", JsonDocument.Parse(content).RootElement.GetProperty("code").GetString());
            Assert.DoesNotContain(newPassword, content);
        }

        Assert.False(await QueryAsync(context => context.Roles.AnyAsync(role => role.Name == "Support")));
        Assert.False(await QueryAsync(context => context.ApiKeys.AnyAsync()));
        Assert.Equal(
            HttpStatusCode.OK,
            (await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword)).StatusCode);

        var status = await SendAsync(HttpMethod.Get, "/api/audit-logs/status", admin);
        Assert.Equal(5, status.GetProperty("writeFailures").GetInt64());
        Assert.Equal("LoginSuccess", status.GetProperty("lastWriteFailureEvent").GetString());
    }

    [Fact]
    public async Task EveryCriticalFlow_IsWrittenInTheTransactionWithoutSecrets()
    {
        var secrets = new List<string> { factory.AdminPassword, userPassword };
        var userId = await CreateUserAsync();
        var admin = await AdminTokenAsync();

        await RunAccessFlowsAsync(userId, admin, secrets);
        var (user, password) = await RunPasswordFlowsAsync(userId, secrets);
        await RunSessionFlowsAsync(user, password);
        await RunTwoFactorFlowsAsync(user, password, secrets);
        user = await RenewAsync(user);
        await RunAdminAccountFlowsAsync(userId, user, admin, secrets);
        user = (await LoginAsync(UserEmail, password)).GetProperty("accessToken").GetString()!;
        await RunOidcFlowsAsync(user, admin, secrets);
        await SendAsync(HttpMethod.Post, "/api/oidc/keys/rotate", admin);
        await SendAsync(
            HttpMethod.Post, "/api/admin/security/revoke-all-sessions", admin, new { keepCurrentSession = true });
        admin = await RenewAsync(admin);

        var logs = await QueryAsync(context => context.AuditLogs.AsNoTracking().ToListAsync());
        var critical = AuditActionCatalog.Criticality
            .Where(item => item.Value == AuditCriticality.Critical)
            .Select(item => item.Key);

        Assert.Empty(critical.Except(logs.Where(log => log.Succeeded).Select(log => log.Action)));
        Assert.DoesNotContain(bestEffort, entry => entry.Succeeded && entry.Action.GetCriticality() == AuditCriticality.Critical);

        var table = JsonSerializer.Serialize(logs);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, table));
        Assert.True((await SendAsync(HttpMethod.Post, "/api/audit-logs/verify", admin)).GetProperty("verified").GetBoolean());
        Assert.Equal(
            0, (await SendAsync(HttpMethod.Get, "/api/audit-logs/status", admin)).GetProperty("writeFailures").GetInt64());
    }

    private async Task RunAccessFlowsAsync(string userId, string admin, List<string> secrets)
    {
        var role = (await SendAsync(
                HttpMethod.Post, "/api/roles", admin, new { name = "Support", isRequestable = true, maxGrantHours = 4 }))
            .GetProperty("id").GetString();
        await SendAsync(HttpMethod.Put, $"/api/roles/{role}/permissions", admin, new { permissions = new[] { "users.read" } });
        await SendAsync(HttpMethod.Post, $"/api/users/{userId}/roles", admin, new { role = "Support" });
        await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/roles/Support", admin);
        await SendAsync(HttpMethod.Patch, $"/api/users/{userId}/status", admin, new { isActive = false });
        await SendAsync(HttpMethod.Patch, $"/api/users/{userId}/status", admin, new { isActive = true });

        var (_, user, refresh) = await ApiTestFactory.SignInAsync(client, UserEmail, userPassword);
        secrets.AddRange([user, refresh]);

        async Task<string?> RequestAsync() => (await SendAsync(
            HttpMethod.Post, "/api/access-requests", user,
            new { roleId = role, hours = 2, reason = "Investigating incident 42" })).GetProperty("id").GetString();

        await SendAsync(HttpMethod.Post, $"/api/access-requests/{await RequestAsync()}/deny", admin, new { note = "Not now" });
        var granted = await RequestAsync();
        await SendAsync(HttpMethod.Post, $"/api/access-requests/{granted}/approve", admin, new { hours = 1 });
        await SendAsync(HttpMethod.Post, $"/api/access-requests/{granted}/revoke", admin, new { });
        await SendAsync(HttpMethod.Put, $"/api/roles/{role}", admin, new { name = "Support team" });
        await SendAsync(HttpMethod.Delete, $"/api/roles/{role}", admin);

        user = await RenewAsync(user);
        var apiKey = await SendAsync(HttpMethod.Post, "/api/api-keys", user, new { name = "CI pipeline" });
        secrets.Add(apiKey.GetProperty("key").GetString()!);
        await SendAsync(HttpMethod.Delete, $"/api/api-keys/{apiKey.GetProperty("apiKey").GetProperty("id").GetString()}", user);
    }

    private async Task<(string Token, string Password)> RunPasswordFlowsAsync(string userId, List<string> secrets)
    {
        var user = (await LoginAsync(UserEmail, userPassword)).GetProperty("accessToken").GetString()!;
        var changed = TestSecrets.NewPassword();
        var reset = TestSecrets.NewPassword();
        var apiKey = await SendAsync(HttpMethod.Post, "/api/api-keys", user, new { name = "Automation" });
        secrets.Add(apiKey.GetProperty("key").GetString()!);

        await SendAsync(
            HttpMethod.Post, "/api/auth/change-password", user,
            new { currentPassword = userPassword, newPassword = changed, confirmNewPassword = changed });
        user = (await LoginAsync(UserEmail, changed)).GetProperty("accessToken").GetString()!;
        await SendAsync(HttpMethod.Put, "/api/users/me", user, new { fullName = "Renamed" });

        using var scope = factory.Services.CreateScope();
        var token = (await scope.ServiceProvider.GetRequiredService<ICredentialService>().GeneratePasswordResetTokenAsync(userId))!;
        await SendAsync(
            HttpMethod.Post, "/api/auth/reset-password", null, new { email = UserEmail, token, newPassword = reset });
        secrets.AddRange([changed, reset, token]);

        return ((await LoginAsync(UserEmail, reset)).GetProperty("accessToken").GetString()!, reset);
    }

    private async Task RunSessionFlowsAsync(string user, string password)
    {
        await LoginAsync(UserEmail, password);
        await SendAsync(HttpMethod.Delete, "/api/sessions/others", user);
        await LoginAsync(UserEmail, password);

        var session = (await SendAsync(HttpMethod.Get, "/api/sessions", user)).EnumerateArray()
            .First(item => !item.GetProperty("isCurrent").GetBoolean())
            .GetProperty("sessionId").GetString();
        await SendAsync(HttpMethod.Delete, $"/api/sessions/{session}", user);

        var (_, _, oldRefresh) = await ApiTestFactory.SignInAsync(client, UserEmail, password);
        using (var renewed = await ApiTestFactory.RefreshAsync(client, oldRefresh))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        }

        using var response = await ApiTestFactory.RefreshAsync(client, oldRefresh);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task RunTwoFactorFlowsAsync(string user, string password, List<string> secrets)
    {
        static IEnumerable<string> Codes(JsonElement response) =>
            response.GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!);

        var sharedKey = (await SendAsync(HttpMethod.Post, "/api/two-factor/setup", user)).GetProperty("sharedKey").GetString()!;
        var first = await SendAsync(HttpMethod.Post, "/api/two-factor/enable", user, new { code = Totp(sharedKey) });
        var second = await SendAsync(HttpMethod.Post, "/api/two-factor/recovery-codes", user, new { code = Totp(sharedKey, 1) });
        user = await RenewAsync(user);
        secrets.AddRange([sharedKey, .. Codes(first), .. Codes(second)]);

        await SendAsync(HttpMethod.Post, "/api/two-factor/disable", user, new { password, code = Codes(second).First() });
    }

    private async Task RunAdminAccountFlowsAsync(string userId, string user, string admin, List<string> secrets)
    {
        var temporary = TestSecrets.NewPassword();
        secrets.Add(temporary);
        await SendAsync(
            HttpMethod.Post, "/api/users", admin,
            new { fullName = "Provisioned", email = "provisioned@example.test", password = temporary, roles = new[] { Roles.User } });

        var sharedKey = (await SendAsync(HttpMethod.Post, "/api/two-factor/setup", user)).GetProperty("sharedKey").GetString()!;
        var enabled = await SendAsync(HttpMethod.Post, "/api/two-factor/enable", user, new { code = Totp(sharedKey) });
        secrets.AddRange([sharedKey, .. enabled.GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!)]);

        await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/two-factor", admin, new { password = factory.AdminPassword });
    }

    private async Task RunOidcFlowsAsync(string user, string admin, List<string> secrets)
    {
        var redirectUris = new[] { "https://app.example.test/cb" };
        var allowedScopes = new[] { "openid", "profile" };
        var created = await SendAsync(
            HttpMethod.Post, "/api/oidc/clients", admin,
            new { clientId = "audited-app", displayName = "Audited App", type = "Confidential", redirectUris, allowedScopes });
        var clientId = created.GetProperty("client").GetProperty("id").GetString();
        await SendAsync(
            HttpMethod.Put, $"/api/oidc/clients/{clientId}", admin,
            new { displayName = "Audited App 2", redirectUris, allowedScopes });
        var rotated = await SendAsync(HttpMethod.Post, $"/api/oidc/clients/{clientId}/rotate-secret", admin);
        secrets.AddRange([created.GetProperty("secret").GetString()!, rotated.GetProperty("secret").GetString()!]);

        await SendAsync(
            HttpMethod.Post, "/api/oidc/consents", user, new { clientId = "audited-app", scopes = new[] { "profile" } });
        var authorization = (await SendAsync(HttpMethod.Get, "/api/oidc/my-authorizations", user))[0]
            .GetProperty("id").GetString();
        await SendAsync(HttpMethod.Delete, $"/api/oidc/my-authorizations/{authorization}", user);
        await SendAsync(HttpMethod.Delete, $"/api/oidc/clients/{clientId}", admin);

        Assert.Empty((await SendAsync(HttpMethod.Get, "/api/oidc/clients", admin)).EnumerateArray());
    }

    private sealed class RecordingAuditService(IAuditService inner, ConcurrentQueue<AuditEntry> recorded) : IAuditService
    {
        public Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken)
        {
            recorded.Enqueue(entry);

            return inner.RecordAsync(entry, cancellationToken);
        }
    }
}
