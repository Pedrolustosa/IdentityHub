using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public sealed class TotpKeyProtectionTests : IDisposable
{
    private const string Email = "totp-owner@example.test";
    private const string LegacyKey = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    private readonly string password = TestSecrets.NewPassword();
    private readonly CapturingLoggerProvider logs = new();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public TotpKeyProtectionTests()
    {
        factory = new ApiTestFactory(
            overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" },
            configure: services => services.AddSingleton<ILoggerProvider>(logs));
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
        logs.Dispose();
    }

    private async Task<string> CreateUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Totp Owner", Email, null, password, Roles.User);

        return created.Value!.Id;
    }

    private async Task<string> TokenAsync() =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, Email, password)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    private async Task<JsonElement> PostAsync(string url, string? token, object? body, HttpStatusCode expected)
    {
        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Post, url, body, token);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{url}: {(int)response.StatusCode} {content}");

        return content.Length == 0 ? default : JsonDocument.Parse(content).RootElement.Clone();
    }

    private async Task<(string SharedKey, string[] RecoveryCodes)> EnableTwoFactorAsync()
    {
        var token = await TokenAsync();
        var sharedKey = (await PostAsync("/api/two-factor/setup", token, null, HttpStatusCode.OK))
            .GetProperty("sharedKey").GetString()!;
        var enabled = await PostAsync(
            "/api/two-factor/enable", token, new { code = AuditEndpointTests.Totp(sharedKey) }, HttpStatusCode.OK);

        return (sharedKey, enabled.GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!).ToArray());
    }

    private async Task<string> ChallengeAsync() =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, Email, password)))
        .GetProperty("challengeToken").GetString()!;

    private async Task<T> WithContextAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<string?> StoredKeyAsync(string userId) =>
        WithContextAsync(context => context.UserTokens
            .Where(token => token.UserId == userId
                && token.LoginProvider == ProtectedUserStore.InternalLoginProvider
                && token.Name == ProtectedUserStore.AuthenticatorKeyName)
            .Select(token => token.Value)
            .SingleAsync());

    private Task<int> StoreRawKeyAsync(string userId, string value) =>
        WithContextAsync(async context =>
        {
            await context.Users.Where(user => user.Id == userId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.TwoFactorLastStep, (long?)null));

            return await context.UserTokens
                .Where(token => token.UserId == userId && token.Name == ProtectedUserStore.AuthenticatorKeyName)
                .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.Value, value));
        });

    private static string Compact(string sharedKey) => sharedKey.Replace(" ", "").ToUpperInvariant();

    private void AssertNoSecretInLogs(params string[] secrets)
    {
        foreach (var log in logs.Logs)
        {
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, log.Message, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(secret, log.Exception?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Cipher_RoundTripsAndPassesLegacyValuesThrough()
    {
        var cipher = new TotpKeyCipher(new EphemeralDataProtectionProvider());
        var stored = cipher.Protect(LegacyKey);

        Assert.StartsWith(TotpKeyCipher.Prefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(LegacyKey, stored, StringComparison.OrdinalIgnoreCase);
        Assert.True(cipher.TryReveal(stored, out var revealed));
        Assert.Equal(LegacyKey, revealed);
        Assert.True(cipher.TryReveal(LegacyKey, out var legacy));
        Assert.Equal(LegacyKey, legacy);
        Assert.True(cipher.TryReveal(null, out var missing));
        Assert.Null(missing);
        Assert.False(new TotpKeyCipher(new EphemeralDataProtectionProvider()).TryReveal(stored, out var foreign));
        Assert.Null(foreign);
    }

    [Fact]
    public async Task Setup_StoresOnlyTheProtectedKey_AndARealCodeSignsIn()
    {
        var userId = await CreateUserAsync();
        var (sharedKey, _) = await EnableTwoFactorAsync();

        var stored = await StoredKeyAsync(userId);
        Assert.StartsWith(TotpKeyCipher.Prefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Compact(sharedKey), stored!, StringComparison.OrdinalIgnoreCase);

        var challenge = await ChallengeAsync();
        var signedIn = await PostAsync(
            "/api/auth/login/two-factor", null,
            new { challengeToken = challenge, code = AuditEndpointTests.Totp(sharedKey, 1) }, HttpStatusCode.OK);

        Assert.False(string.IsNullOrEmpty(signedIn.GetProperty("accessToken").GetString()));
        AssertNoSecretInLogs(Compact(sharedKey));
    }

    [Fact]
    public async Task LegacyPlaintextKeys_StillWork_AndAreProtectedOnceAtStartup()
    {
        var userId = await CreateUserAsync();
        await EnableTwoFactorAsync();
        await StoreRawKeyAsync(userId, LegacyKey);

        using (var scope = factory.Services.CreateScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<ITwoFactorService>()
                .VerifyAuthenticatorCodeAsync(userId, AuditEndpointTests.Totp(LegacyKey)));
        }

        async Task<int> ProtectAsync()
        {
            using var scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<TotpKeyProtection>().RunAsync(CancellationToken.None);
        }

        Assert.Equal(1, await ProtectAsync());
        var stored = await StoredKeyAsync(userId);
        Assert.StartsWith(TotpKeyCipher.Prefix, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(LegacyKey, stored!, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(0, await ProtectAsync());
        Assert.Equal(stored, await StoredKeyAsync(userId));
        Assert.Single(logs.Logs, log => log.Message == "TOTP_KEYS_PROTECTED count=1 failed=0");

        var challenge = await ChallengeAsync();
        await PostAsync(
            "/api/auth/login/two-factor", null,
            new { challengeToken = challenge, code = AuditEndpointTests.Totp(LegacyKey, 1) }, HttpStatusCode.OK);
        AssertNoSecretInLogs(LegacyKey);
    }

    [Fact]
    public async Task KeyFromAnotherKeyRing_FailsGenerically_IsAudited_AndRecoveryCodesStillWork()
    {
        var userId = await CreateUserAsync();
        var (sharedKey, recoveryCodes) = await EnableTwoFactorAsync();
        var foreign = new TotpKeyCipher(new EphemeralDataProtectionProvider()).Protect(Compact(sharedKey));
        await StoreRawKeyAsync(userId, foreign);
        var wrongCode = AuditEndpointTests.Totp(sharedKey) == "000000" ? "111111" : "000000";

        var unreadable = await PostAsync(
            "/api/auth/login/two-factor", null,
            new { challengeToken = await ChallengeAsync(), code = AuditEndpointTests.Totp(sharedKey) },
            HttpStatusCode.Unauthorized);
        var wrong = await PostAsync(
            "/api/auth/login/two-factor", null,
            new { challengeToken = await ChallengeAsync(), code = wrongCode },
            HttpStatusCode.Unauthorized);

        Assert.Equal(wrong.GetProperty("code").GetString(), unreadable.GetProperty("code").GetString());
        Assert.Equal(wrong.GetProperty("detail").GetString(), unreadable.GetProperty("detail").GetString());

        var audits = await WithContextAsync(context => context.AuditLogs
            .Where(log => log.Action == AuditAction.TotpKeyUnreadable)
            .ToListAsync());
        Assert.Equal(2, audits.Count);
        Assert.All(audits, audit =>
        {
            Assert.Equal(userId, audit.ActorUserId);
            Assert.Null(audit.Details);
            Assert.False(audit.Succeeded);
        });

        var signedIn = await PostAsync(
            "/api/auth/login/two-factor", null,
            new { challengeToken = await ChallengeAsync(), recoveryCode = recoveryCodes[0] }, HttpStatusCode.OK);
        var token = signedIn.GetProperty("accessToken").GetString()!;

        await PostAsync("/api/two-factor/disable", token, new { password, code = recoveryCodes[1] }, HttpStatusCode.NoContent);

        var signedInWithoutTwoFactor = await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, Email, password));
        Assert.False(signedInWithoutTwoFactor.GetProperty("requiresTwoFactor").GetBoolean());
        AssertNoSecretInLogs(Compact(sharedKey), foreign, recoveryCodes[0], recoveryCodes[1]);
    }
}
