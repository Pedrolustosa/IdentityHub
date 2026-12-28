using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using IdentityHub.Api.Authentication;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class ApiKeyRevocationTests : IDisposable
{
    private readonly string password = TestSecrets.NewPassword();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public ApiKeyRevocationTests()
    {
        factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    public static TheoryData<string> RevokingFlows => ["change_password", "reset_password", "deactivate", "revoke_all"];

    public static TheoryData<string> PreservingFlows => ["sessions_others", "two_factor"];

    private async Task<string> LoginAsync(string email, string secret)
    {
        var body = await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, secret));
        return body.GetProperty("auth").GetProperty("accessToken").GetString()!;
    }

    private async Task<(string UserId, string Email, string Token)> CreateUserAsync()
    {
        var email = $"member-{Guid.NewGuid():N}@example.test";
        using var scope = factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Member", email, null, password, Roles.User);

        return (created.Value!.Id, email, await LoginAsync(email, password));
    }

    private async Task<string> CreateKeyAsync(string token, ApiKeyScope scope)
    {
        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/api-keys", new { name = $"Key {scope}", scope }, token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await ApiTestFactory.ReadAsync(response)).GetProperty("key").GetString()!;
    }

    private async Task<HttpStatusCode> UseKeyAsync(string key)
    {
        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, "/api/users/me", headers: (ApiKeyAuthenticationDefaults.HeaderName, key));

        return response.StatusCode;
    }

    private async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<List<Domain.Entities.AuditLog>> RevocationEventsAsync() => QueryAsync(context =>
        context.AuditLogs.AsNoTracking().Where(log => log.Action == AuditAction.ApiKeysRevoked).ToListAsync());

    private async Task SendOkAsync(HttpMethod method, string url, object? body, string? token)
    {
        using var response = await ApiTestFactory.SendAsync(client, method, url, body, token);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url} returned {(int)response.StatusCode}");
    }

    private async Task RunAsync(string flow, (string UserId, string Email, string Token) user)
    {
        var admin = await LoginAsync(TestSecrets.AdminEmail, factory.AdminPassword);
        var next = TestSecrets.NewPassword();

        switch (flow)
        {
            case "change_password":
                await SendOkAsync(
                    HttpMethod.Post, "/api/auth/change-password",
                    new { currentPassword = password, newPassword = next, confirmNewPassword = next }, user.Token);
                break;
            case "reset_password":
                string token;
                using (var scope = factory.Services.CreateScope())
                {
                    token = (await scope.ServiceProvider.GetRequiredService<ICredentialService>()
                        .GeneratePasswordResetTokenAsync(user.UserId))!;
                }

                await SendOkAsync(
                    HttpMethod.Post, "/api/auth/reset-password", new { email = user.Email, token, newPassword = next }, null);
                break;
            case "deactivate":
                await SendOkAsync(HttpMethod.Patch, $"/api/users/{user.UserId}/status", new { isActive = false }, admin);
                await SendOkAsync(HttpMethod.Patch, $"/api/users/{user.UserId}/status", new { isActive = true }, admin);
                break;
            case "revoke_all":
                await SendOkAsync(
                    HttpMethod.Post, "/api/admin/security/revoke-all-sessions", new { keepCurrentSession = false }, admin);
                break;
            case "sessions_others":
                await SendOkAsync(HttpMethod.Delete, "/api/sessions/others", null, user.Token);
                break;
            case "two_factor":
                await RunTwoFactorAsync(user.Token);
                break;
        }
    }

    private async Task RunTwoFactorAsync(string token)
    {
        using var setup = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/two-factor/setup", null, token);
        var sharedKey = (await ApiTestFactory.ReadAsync(setup)).GetProperty("sharedKey").GetString()!;

        using var enabled = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/two-factor/enable", new { code = AuditEndpointTests.Totp(sharedKey) }, token);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        using var regenerated = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/two-factor/recovery-codes", new { code = AuditEndpointTests.Totp(sharedKey, 1) },
            token);
        Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
        var code = (await ApiTestFactory.ReadAsync(regenerated)).GetProperty("recoveryCodes")
            .EnumerateArray().First().GetString();

        await SendOkAsync(HttpMethod.Post, "/api/two-factor/disable", new { password, code }, await RenewAsync(token));
    }

    private async Task<string> RenewAsync(string token)
    {
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToList();
        using var scope = factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .FindByIdAsync(claims.Single(claim => claim.Type == "sub").Value);

        return scope.ServiceProvider.GetRequiredService<ITokenService>()
            .CreateAccessToken(user!, Guid.Parse(claims.Single(claim => claim.Type == "sid").Value)).Token;
    }

    [Theory]
    [MemberData(nameof(RevokingFlows))]
    public async Task RevokingFlow_RevokesEveryActiveKeyOfTheUserAndRecordsTheCount(string flow)
    {
        var user = await CreateUserAsync();
        var other = await CreateUserAsync();
        var keys = new[]
        {
            await CreateKeyAsync(user.Token, ApiKeyScope.FullAccess),
            await CreateKeyAsync(user.Token, ApiKeyScope.ReadOnly)
        };
        var otherKey = await CreateKeyAsync(other.Token, ApiKeyScope.ReadOnly);
        Assert.Equal(HttpStatusCode.OK, await UseKeyAsync(keys[0]));

        await RunAsync(flow, user);

        foreach (var key in keys)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await UseKeyAsync(key));
        }

        var global = flow == "revoke_all";
        Assert.Equal(global ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, await UseKeyAsync(otherKey));
        Assert.Equal(
            global ? 0 : 1,
            await QueryAsync(context => context.ApiKeys.CountAsync(key => key.RevokedAt == null)));

        var entry = Assert.Single(await RevocationEventsAsync());
        Assert.True(entry.Succeeded);
        Assert.Equal(global ? null : user.UserId, entry.TargetUserId);
        Assert.Equal($"reason {Reason(flow)}; count {(global ? 3 : 2)}", entry.Details);
        Assert.DoesNotContain(keys[0][..12], JsonSerializer.Serialize(entry));
    }

    [Theory]
    [MemberData(nameof(PreservingFlows))]
    public async Task PreservingFlow_KeepsTheKeysWorking(string flow)
    {
        var user = await CreateUserAsync();
        var key = await CreateKeyAsync(user.Token, ApiKeyScope.ReadOnly);

        await RunAsync(flow, user);

        Assert.Equal(HttpStatusCode.OK, await UseKeyAsync(key));
        Assert.Empty(await RevocationEventsAsync());
    }

    [Fact]
    public async Task RevokingFlow_WithoutKeys_RecordsNoRevocationEvent()
    {
        var user = await CreateUserAsync();

        await RunAsync("change_password", user);

        Assert.Empty(await RevocationEventsAsync());
        Assert.True(await QueryAsync(context => context.AuditLogs.AnyAsync(log => log.Action == AuditAction.PasswordChanged)));
    }

    [Fact]
    public async Task RevokingFlow_WhenTheAuditFails_KeepsTheKeys()
    {
        var user = await CreateUserAsync();
        var key = await CreateKeyAsync(user.Token, ApiKeyScope.FullAccess);
        var next = TestSecrets.NewPassword();
        await QueryAsync(context => context.Database.ExecuteSqlRawAsync(AuditTestHost.BlockInserts));

        using var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = password, newPassword = next, confirmNewPassword = next }, user.Token);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await UseKeyAsync(key));
        Assert.Equal(1, await QueryAsync(context => context.ApiKeys.CountAsync(item => item.RevokedAt == null)));
    }

    private static string Reason(string flow) => flow switch
    {
        "change_password" => ApiKeyRevocation.Label(ApiKeyRevocationReason.PasswordChanged),
        "reset_password" => ApiKeyRevocation.Label(ApiKeyRevocationReason.PasswordReset),
        "deactivate" => ApiKeyRevocation.Label(ApiKeyRevocationReason.UserDeactivated),
        _ => ApiKeyRevocation.Label(ApiKeyRevocationReason.AllSessionsRevoked)
    };
}
