using System.Net;
using IdentityHub.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics.Metrics;
using IdentityHub.Infrastructure.Telemetry;

namespace IdentityHub.Tests;

public class LoginLockoutTests
{
    [Fact]
    public async Task FiveWrongPasswords_LockTheAccountWithTheSameMessageAsAnUnknownUser()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var details = new HashSet<string?>();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            details.Add(await RejectedDetailAsync(client, TestSecrets.AdminEmail, "Wrong-Password-1"));
        }

        details.Add(await RejectedDetailAsync(client, TestSecrets.AdminEmail, factory.AdminPassword));
        details.Add(await RejectedDetailAsync(client, "ghost@identityhub.test", "Wrong-Password-1"));

        Assert.Single(details);
    }

    [Fact]
    public async Task WrongPasswords_NeverReactivateADeactivatedAccount()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        const string email = "inactive@identityhub.test";
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            userId = (await identity.CreateUserAsync("Inactive", email, null, TestSecrets.NewPassword(), "User")).Value!.Id;
            await identity.SetActiveAsync(userId, false);
        }

        for (var attempt = 0; attempt < 6; attempt++)
        {
            await RejectedDetailAsync(client, email, "Wrong-Password-1");
        }

        using var check = factory.Services.CreateScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<IIdentityService>().IsActiveAsync(userId));
    }

    private static async Task<string?> RejectedDetailAsync(HttpClient client, string email, string password)
    {
        var response = await ApiTestFactory.LoginAsync(client, email, password);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        return (await ApiTestFactory.ReadAsync(response)).GetProperty("detail").GetString();
    }

    [Fact]
    public async Task Lockout_IsCountedOnceAndLoginsCarryTheirFinalResult()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var telemetry = new MetricCollector(factory.Services.GetRequiredService<IMeterFactory>());

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await RejectedDetailAsync(client, TestSecrets.AdminEmail, "Wrong-Password-1");
        }

        await RejectedDetailAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        await RejectedDetailAsync(client, TestSecrets.AdminEmail, "Wrong-Password-1");

        telemetry.Single(MetricNames.Lockouts);
        Assert.Equal(
            ["invalid_credentials", "invalid_credentials", "invalid_credentials", "invalid_credentials",
                "invalid_credentials", "locked", "locked"],
            telemetry.Of(MetricNames.Logins).Select(item => item.Tag(MetricNames.ResultTag)).ToList());
        Assert.Equal(7, telemetry.Of(MetricNames.LoginDuration).Count);
    }
}
