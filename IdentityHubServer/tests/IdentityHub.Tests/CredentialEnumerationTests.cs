using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class CredentialEnumerationTests
{
    private const string WrongPassword = "Wrong-Password-1";

    private readonly CountingPasswordHasher hasher = new();

    private ApiTestFactory CreateFactory() =>
        new(configure: services => services.AddSingleton<IPasswordHasher<ApplicationUser>>(hasher));

    private async Task<(HttpStatusCode Status, string? Code, string? Detail, int Verifications)> LoginAsync(
        HttpClient client, string email, string password)
    {
        var before = hasher.Verifications;
        var response = await ApiTestFactory.LoginAsync(client, email, password);
        var verifications = hasher.Verifications - before;

        if (response.StatusCode == HttpStatusCode.OK)
        {
            return (response.StatusCode, null, null, verifications);
        }

        var body = await ApiTestFactory.ReadAsync(response);

        return (
            response.StatusCode,
            body.TryGetProperty("code", out var code) ? code.GetString() : null,
            body.GetProperty("detail").GetString(),
            verifications);
    }

    private static async Task<string> CreateUserAsync(ApiTestFactory factory, string email, string password, bool active)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var userId = (await identity.CreateUserAsync("Member", email, null, password, "User")).Value!.Id;

        if (!active)
        {
            await identity.SetActiveAsync(userId, false);
        }

        return userId;
    }

    [Fact]
    public async Task CredentialFailures_RunOneHashCheckAndAnswerTheSame()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var inactivePassword = TestSecrets.NewPassword();
        await CreateUserAsync(factory, "inactive@identityhub.test", inactivePassword, active: false);

        var unknown = await LoginAsync(client, "ghost@identityhub.test", WrongPassword);
        var wrong = await LoginAsync(client, TestSecrets.AdminEmail, WrongPassword);
        var inactive = await LoginAsync(client, "inactive@identityhub.test", WrongPassword);

        Assert.Equal((HttpStatusCode.Unauthorized, "invalid_credentials", "Invalid email or password.", 1), unknown);
        Assert.Equal(unknown, wrong);
        Assert.Equal(unknown, inactive);
    }

    [Fact]
    public async Task CorrectPasswords_StillWorkAndADeactivatedAccountKeepsItsCode()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var password = TestSecrets.NewPassword();
        await CreateUserAsync(factory, "inactive@identityhub.test", password, active: false);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword)).Status);

        var inactive = await LoginAsync(client, "inactive@identityhub.test", password);
        Assert.Equal((HttpStatusCode.Forbidden, "account_deactivated", 1), (inactive.Status, inactive.Code, inactive.Verifications));
    }

    [Fact]
    public async Task LockedAccount_AlsoRunsOneHashCheckAndLooksLikeAWrongPassword()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await LoginAsync(client, TestSecrets.AdminEmail, WrongPassword);
        }

        var locked = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var unknown = await LoginAsync(client, "ghost@identityhub.test", WrongPassword);

        Assert.Equal(unknown, locked);
    }

    [Fact]
    public void DecoyHash_IsCreatedOnceWithTheApplicationHasher()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateHttpsClient();
        var decoy = factory.Services.GetRequiredService<PasswordDecoy>();

        Assert.Same(decoy, factory.Services.GetRequiredService<PasswordDecoy>());
        Assert.StartsWith("AQAAAA", decoy.Hash);
        Assert.True(hasher.Hashes >= 1);
    }
}
