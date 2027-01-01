using System.Net;
using System.Text.Json;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public sealed class UnicodeSweepTests : IDisposable
{
    private readonly ApiTestFactory factory = new(
        overrides: new Dictionary<string, string?> { ["SeedAdmin:RequirePasswordChange"] = "false" });

    private readonly HttpClient client;

    public UnicodeSweepTests() => client = factory.CreateHttpsClient();

    public void Dispose()
    {
        client.Dispose();
        factory.Dispose();
    }

    public static TheoryData<string> HttpHostile =>
    [
        "a\uFFFEb",
        "\uFFFF",
        "\uFDD0",
        "a\u0000b",
        "a\u001Fb",
    ];

    private async Task<string> AdminTokenAsync()
    {
        using var response = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ApiTestFactory.ReadAsync(response);

        return body.GetProperty("auth").GetProperty("accessToken").GetString()!;
    }

    private static void AssertRejected(HttpResponseMessage response, JsonElement body)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.InvalidRequest, body.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("correlationId").GetString()));
    }

    private async Task AssertRejectedAsync(HttpResponseMessage response)
    {
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertRejected(response, await ApiTestFactory.ReadAsync(response));
    }

    [Theory]
    [MemberData(nameof(HttpHostile))]
    public async Task AnonymousRoutes_RejectMalformedText_WithoutServerError(string hostile)
    {
        using var login = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/login", new { email = hostile, password = "Whatever1!" });
        await AssertRejectedAsync(login);

        using var register = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/register",
            new { fullName = hostile, email = "person@identityhub.test", password = "Whatever1!", role = Roles.User, language = "en" });
        await AssertRejectedAsync(register);

        using var registerEmail = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/register",
            new { fullName = "Valid Name", email = hostile + "@identityhub.test", password = "Whatever1!", role = Roles.User, language = "en" });
        await AssertRejectedAsync(registerEmail);

        using var forgot = await ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/forgot-password", new { email = hostile + "@identityhub.test", language = "en" });
        await AssertRejectedAsync(forgot);
    }

    [Theory]
    [MemberData(nameof(HttpHostile))]
    public async Task AuthenticatedRoutes_RejectMalformedText_WithoutServerError(string hostile)
    {
        var token = await AdminTokenAsync();

        using var profile = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, "/api/users/me", new { fullName = hostile, phoneNumber = (string?)null }, token);
        await AssertRejectedAsync(profile);

        using var users = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, $"/api/users?search={Uri.EscapeDataString(hostile)}", null, token);
        await AssertRejectedAsync(users);

        using var audit = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, $"/api/audit-logs?search={Uri.EscapeDataString(hostile)}", null, token);
        await AssertRejectedAsync(audit);
    }

    [Fact]
    public async Task LegitimateText_IsAcceptedEverywhere()
    {
        var token = await AdminTokenAsync();

        using var profile = await ApiTestFactory.SendAsync(
            client, HttpMethod.Put, "/api/users/me", new { fullName = "Zoé 😀 你好", phoneNumber = (string?)null }, token);
        Assert.True(profile.IsSuccessStatusCode, $"profile update returned {(int)profile.StatusCode}");

        using var search = await ApiTestFactory.SendAsync(
            client, HttpMethod.Get, $"/api/users?search={Uri.EscapeDataString("josé")}", null, token);
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
    }

    [Fact]
    public async Task LegacyMalformedStoredName_DoesNotBreakUserListing()
    {
        string userId;

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var created = await identity.CreateUserAsync(
                "Legacy Person", "legacy@identityhub.test", null, factory.AdminPassword, Roles.User);
            userId = created.Value!.Id;

            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
                .Where(item => item.Id == userId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.FullName, "a\uFFFEb"));
        }

        var token = await AdminTokenAsync();

        using var listing = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users?pageSize=50", null, token);
        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);

        using var scopeCheck = factory.Services.CreateScope();
        var stored = await scopeCheck.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .AsNoTracking().FirstAsync(item => item.Id == userId);
        Assert.Equal("a\uFFFEb", stored.FullName);
    }
}
