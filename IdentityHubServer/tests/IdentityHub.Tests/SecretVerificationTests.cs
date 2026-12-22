using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class SecretVerificationTests : IDisposable
{
    private readonly string password = TestSecrets.NewPassword();
    private readonly ApiTestFactory factory;
    private readonly HttpClient client;

    public SecretVerificationTests()
    {
        factory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["RateLimiting:ChangePassword:PermitLimit"] = "20",
            ["RateLimiting:TwoFactor:PermitLimit"] = "5"
        });
        client = factory.CreateHttpsClient();
    }

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    private sealed record Tokens(string Access, string Refresh);

    private async Task<Tokens> LoginAsync(string email, string? secret = null)
    {
        var session = await ApiTestFactory.SignInAsync(client, email, secret ?? password);

        return new(session.Access, session.Refresh);
    }

    private async Task<(string UserId, string Email, Tokens Tokens)> CreateUserAsync()
    {
        var email = $"member-{Guid.NewGuid():N}@example.test";
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            userId = (await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", email, null, password, Roles.User)).Value!.Id;
        }

        return (userId, email, await LoginAsync(email));
    }

    [Fact]
    public async Task ChangePassword_AfterFiveFailures_BlocksTheUserFromThatOrigin()
    {
        var user = await CreateUserAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var wrongNext = TestSecrets.NewPassword();
            using var failed = await ApiTestFactory.SendAsync(
                client, HttpMethod.Post, "/api/auth/change-password",
                new { currentPassword = "Wrong-Password-1", newPassword = wrongNext, confirmNewPassword = wrongNext },
                user.Tokens.Access);
            Assert.Equal(HttpStatusCode.BadRequest, failed.StatusCode);
        }

        var next = TestSecrets.NewPassword();
        using var locked = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = password, newPassword = next, confirmNewPassword = next },
            user.Tokens.Access);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.NotNull(locked.Headers.RetryAfter);
        Assert.Equal(
            ErrorCodes.LoginTemporarilyBlocked, (await ApiTestFactory.ReadAsync(locked)).GetProperty("code").GetString());

        using var elsewhere = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = password, newPassword = next, confirmNewPassword = next },
            user.Tokens.Access, (ApiTestFactory.RemoteIpHeader, "198.51.100.20"));
        Assert.Equal(HttpStatusCode.NoContent, elsewhere.StatusCode);

        using var scope = factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.ActorUserId == user.UserId)
            .Select(log => log.Action)
            .ToListAsync();
        Assert.Contains(AuditAction.PasswordVerificationFailed, logs);
        Assert.Single(logs, action => action == AuditAction.LoginBlocked);
    }

    [Fact]
    public async Task ChangePassword_AfterTheConfiguredLimit_IsRateLimited()
    {
        using var limitedFactory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["RateLimiting:ChangePassword:PermitLimit"] = "5"
        });
        using var limitedClient = limitedFactory.CreateHttpsClient();
        var email = $"limited-{Guid.NewGuid():N}@example.test";

        using (var scope = limitedFactory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", email, null, password, Roles.User);
        }

        var token = (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(limitedClient, email, password)))
            .GetProperty("auth").GetProperty("accessToken").GetString()!;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await ApiTestFactory.SendAsync(
                limitedClient, HttpMethod.Post, "/api/auth/change-password", new { }, token);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await ApiTestFactory.SendAsync(
            limitedClient, HttpMethod.Post, "/api/auth/change-password", new { }, token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(ErrorCodes.RateLimited, (await ApiTestFactory.ReadAsync(limited)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ChangePassword_RevokesOtherSessions()
    {
        var user = await CreateUserAsync();
        var second = await LoginAsync(user.Email);
        var next = TestSecrets.NewPassword();

        using var changed = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = password, newPassword = next, confirmNewPassword = next },
            user.Tokens.Access);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(changed));

        using var refresh = await ApiTestFactory.RefreshAsync(client, second.Refresh);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task ProfileUpdate_WithPasswordFields_NeverChangesThePassword()
    {
        var user = await CreateUserAsync();
        var second = await LoginAsync(user.Email);

        using var updated = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, "/api/users/me",
            new { fullName = "Member", currentPassword = password, newPassword = TestSecrets.NewPassword() },
            user.Tokens.Access);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using var refresh = await ApiTestFactory.RefreshAsync(client, second.Refresh);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ApiTestFactory.LoginAsync(client, user.Email, password)).StatusCode);
    }

    [Fact]
    public async Task ResetPassword_RevokesRefreshTokensAndIncrementsTokenVersion()
    {
        var user = await CreateUserAsync();
        var session = await LoginAsync(user.Email);
        string token;

        using (var scope = factory.Services.CreateScope())
        {
            token = (await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .GeneratePasswordResetTokenAsync(user.UserId))!;
        }

        var next = TestSecrets.NewPassword();
        using var reset = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password",
            new { email = user.Email, token, newPassword = next });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.True(ApiTestFactory.ClearsRefreshCookie(reset));

        using var refresh = await ApiTestFactory.RefreshAsync(client, session.Refresh);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        using var check = factory.Services.CreateScope();
        Assert.Equal(1, check.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .Where(item => item.Id == user.UserId).Select(item => item.TokenVersion).Single());
    }

    [Fact]
    public async Task DisableTwoFactor_IsRateLimitedByChangePasswordPolicy()
    {
        using var limitedFactory = new ApiTestFactory(overrides: new()
        {
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["RateLimiting:ChangePassword:PermitLimit"] = "5"
        });
        using var limitedClient = limitedFactory.CreateHttpsClient();
        var email = $"2fa-{Guid.NewGuid():N}@example.test";

        using (var scope = limitedFactory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", email, null, password, Roles.User);
        }

        var token = (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(limitedClient, email, password)))
            .GetProperty("auth").GetProperty("accessToken").GetString()!;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await ApiTestFactory.SendAsync(
                limitedClient, HttpMethod.Post, "/api/two-factor/disable",
                new { password = "Wrong-Password-1", code = "000000" }, token);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using var limited = await ApiTestFactory.SendAsync(
            limitedClient, HttpMethod.Post, "/api/two-factor/disable",
            new { password = "Wrong-Password-1", code = "000000" }, token);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter?.Delta > TimeSpan.Zero);
    }
}
