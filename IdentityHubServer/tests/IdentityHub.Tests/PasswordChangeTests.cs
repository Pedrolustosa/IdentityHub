using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class PasswordChangeTests
{
    private static Task<HttpResponseMessage> ChangeAsync(HttpClient client, string token, string current, string next) =>
        ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new { currentPassword = current, newPassword = next, confirmNewPassword = next }, token);

    private static async Task<JsonElement> LoginAsync(HttpClient client, string password)
    {
        var response = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiTestFactory.ReadAsync(response);
    }

    private static bool HasClaim(string token) =>
        new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.Any(claim => claim is { Type: "pwd_change", Value: "true" });

    [Fact]
    public async Task SeededAdmin_MustChangeThePasswordBeforeUsingTheApi()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        var login = await LoginAsync(client, factory.AdminPassword);
        var auth = login.GetProperty("auth");
        Assert.True(login.GetProperty("mustChangePassword").GetBoolean());
        Assert.True(auth.GetProperty("mustChangePassword").GetBoolean());
        Assert.False(auth.GetProperty("user").TryGetProperty("mustChangePassword", out _));
        Assert.True(HasClaim(auth.GetProperty("accessToken").GetString()!));

        var refreshed = await ApiTestFactory.ReadAsync(await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/refresh-token",
            new { refreshToken = auth.GetProperty("refreshToken").GetString() }));
        Assert.True(refreshed.GetProperty("mustChangePassword").GetBoolean());

        var token = refreshed.GetProperty("accessToken").GetString()!;
        var refreshToken = refreshed.GetProperty("refreshToken").GetString();

        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, "/api/users"), (HttpMethod.Get, "/api/users/me/permissions"),
                     (HttpMethod.Get, "/api/sessions"), (HttpMethod.Get, "/api/api-keys"),
                     (HttpMethod.Post, "/api/oidc/session")
                 })
        {
            var blocked = await ApiTestFactory.SendAsync(client, method, url, token: token);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal("application/problem+json", blocked.Content.Headers.ContentType?.MediaType);
            Assert.Equal(
                "password_change_required", (await ApiTestFactory.ReadAsync(blocked)).GetProperty("code").GetString());
        }

        Assert.Equal(
            HttpStatusCode.OK, (await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", token: token)).StatusCode);

        var newPassword = TestSecrets.NewPassword();
        Assert.Equal(
            HttpStatusCode.NoContent, (await ChangeAsync(client, token, factory.AdminPassword, newPassword)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/refresh-token", new { refreshToken })).StatusCode);

        var second = await LoginAsync(client, newPassword);
        var secondToken = second.GetProperty("auth").GetProperty("accessToken").GetString()!;
        Assert.False(second.GetProperty("mustChangePassword").GetBoolean());
        Assert.False(HasClaim(secondToken));
        Assert.Equal(
            HttpStatusCode.OK, (await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users", token: secondToken)).StatusCode);

        using var scope = factory.Services.CreateScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(log => log.Action == AuditAction.PasswordChanged).ToListAsync();
        Assert.True(Assert.Single(logs).Succeeded);
    }

    [Fact]
    public async Task InvalidChanges_FailAndKeepTheChangePending()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var login = await LoginAsync(client, factory.AdminPassword);
        var token = login.GetProperty("auth").GetProperty("accessToken").GetString()!;

        var wrong = await ChangeAsync(client, token, TestSecrets.NewPassword(), TestSecrets.NewPassword());
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal("invalid_password", (await ApiTestFactory.ReadAsync(wrong)).GetProperty("code").GetString());

        var same = await ChangeAsync(client, token, factory.AdminPassword, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
        Assert.Equal("password_unchanged", (await ApiTestFactory.ReadAsync(same)).GetProperty("code").GetString());

        Assert.Equal(
            HttpStatusCode.BadRequest, (await ChangeAsync(client, token, factory.AdminPassword, "weakvalue")).StatusCode);

        var mismatch = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/change-password",
            new
            {
                currentPassword = factory.AdminPassword,
                newPassword = TestSecrets.NewPassword(),
                confirmNewPassword = TestSecrets.NewPassword()
            },
            token);
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        Assert.True((await LoginAsync(client, factory.AdminPassword)).GetProperty("mustChangePassword").GetBoolean());
    }

    [Fact]
    public async Task Logout_IsAllowedWhileTheChangeIsPending()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var auth = (await LoginAsync(client, factory.AdminPassword)).GetProperty("auth");

        var response = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/logout",
            new { refreshToken = auth.GetProperty("refreshToken").GetString() },
            auth.GetProperty("accessToken").GetString());

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ResetByEmail_ClearsThePendingChange()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var newPassword = TestSecrets.NewPassword();
        string token;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            var user = await identity.FindByEmailAsync(TestSecrets.AdminEmail);
            token = (await identity.GeneratePasswordResetTokenAsync(user!.Id))!;
        }

        var reset = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/reset-password",
            new { email = TestSecrets.AdminEmail, token, newPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False((await LoginAsync(client, newPassword)).GetProperty("mustChangePassword").GetBoolean());
    }
}
