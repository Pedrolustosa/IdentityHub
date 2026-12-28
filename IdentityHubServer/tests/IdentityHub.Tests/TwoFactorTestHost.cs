using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

internal sealed class TwoFactorTestHost : IDisposable
{
    public const string Email = "two-factor-owner@example.test";

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(30);

    private readonly ApiTestFactory factory;

    public TwoFactorTestHost()
    {
        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Clock = new ManualTimeProvider(DateTimeOffset.FromUnixTimeSeconds((step * 30) + 5).UtcDateTime);
        factory = new ApiTestFactory(
            overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" },
            configure: services => services.AddSingleton<TimeProvider>(Clock));
        Client = factory.CreateHttpsClient();
    }

    public ManualTimeProvider Clock { get; }

    public HttpClient Client { get; }

    public string Password { get; } = TestSecrets.NewPassword();

    public string AdminPassword => factory.AdminPassword;

    public void Dispose()
    {
        Client.Dispose();
        factory.Dispose();
    }

    public void AdvanceSteps(int steps) => Clock.Advance(Step * steps);

    public string Code(string sharedKey, int stepOffset = 0) =>
        AuditEndpointTests.Totp(sharedKey, Clock.GetUtcNow() + (Step * stepOffset));

    public string NextCode(string sharedKey)
    {
        AdvanceSteps(1);

        return Code(sharedKey);
    }

    public async Task<(string UserId, string Token)> CreateUserAsync()
    {
        using var scope = factory.Services.CreateScope();
        var created = await scope.ServiceProvider.GetRequiredService<IAccountService>()
            .CreateUserAsync("Two Factor Owner", Email, null, Password, Roles.User);

        return (created.Value!.Id, (await ApiTestFactory.SignInAsync(Client, Email, Password)).Access);
    }

    public async Task<(string UserId, string Token, string SharedKey)> CreateUserWithTwoFactorAsync()
    {
        var (userId, token) = await CreateUserAsync();
        var sharedKey = await SetupAsync(token);
        using var enabled = await SendAsync("/api/two-factor/enable", new { code = NextCode(sharedKey) }, token);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        return (userId, token, sharedKey);
    }

    public async Task<string> AdminTokenAsync() =>
        (await ApiTestFactory.SignInAsync(Client, TestSecrets.AdminEmail, AdminPassword)).Access;

    public async Task<string> SetupAsync(string token)
    {
        using var setup = await SendAsync("/api/two-factor/setup", null, token);

        return (await ApiTestFactory.ReadAsync(setup)).GetProperty("sharedKey").GetString()!;
    }

    public async Task<string> ChallengeAsync()
    {
        using var response = await ApiTestFactory.LoginAsync(Client, Email, Password);

        return (await ApiTestFactory.ReadAsync(response)).GetProperty("challengeToken").GetString()!;
    }

    public Task<HttpResponseMessage> SendAsync(string url, object? body, string? token = null) =>
        ApiTestFactory.SendAsync(Client, HttpMethod.Post, url, body, token);

    public async Task SendOkAsync(HttpMethod method, string url, object? body, string token)
    {
        using var response = await ApiTestFactory.SendAsync(Client, method, url, body, token);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode}");
    }

    public async Task<(HttpStatusCode Status, string? Code)> CompleteAsync(string challengeToken, string code)
    {
        using var response = await SendAsync("/api/auth/login/two-factor", new { challengeToken, code });

        return await OutcomeAsync(response);
    }

    public static async Task<(HttpStatusCode Status, string? Code)> OutcomeAsync(HttpResponseMessage response)
    {
        var body = await ApiTestFactory.ReadAsync(response);

        return (response.StatusCode, body.TryGetProperty("code", out var code) ? code.GetString() : null);
    }

    public async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public Task<long?> LastStepAsync(string userId) =>
        QueryAsync(context => context.Users.Where(user => user.Id == userId)
            .Select(user => user.TwoFactorLastStep).SingleAsync());
}
