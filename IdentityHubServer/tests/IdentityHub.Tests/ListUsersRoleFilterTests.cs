using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class ListUsersRoleFilterTests
{
    [Fact]
    public async Task Filter_ByCustomRole_ReturnsOnlyMembers()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var admin = await LoginAdminAsync(client, factory);

        using (var scope = factory.Services.CreateScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityService>();
            var created = await identity.CreateRoleAsync("SupportDesk", null, false, null, CancellationToken.None);
            await identity.SetRolePermissionsAsync(created.Value!.Id, [Permissions.UsersRead], CancellationToken.None);

            var member = await identity.CreateUserAsync("Member One", "member@identityhub.test", null, factory.AdminPassword, Roles.User);
            await identity.AddToRoleAsync(member.Value!.Id, "SupportDesk");
            await identity.CreateUserAsync("Other User", "other@identityhub.test", null, factory.AdminPassword, Roles.User);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users?role=supportdesk&page=1&pageSize=10");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal("member@identityhub.test", body.RootElement.GetProperty("items")[0].GetProperty("email").GetString());
    }

    [Fact]
    public async Task Filter_UnknownRole_ReturnsInvalidRole()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var admin = await LoginAdminAsync(client, factory);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users?role=DoesNotExist");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_role", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Filter_SystemRole_StillWorks()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var admin = await LoginAdminAsync(client, factory);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/users?role=Admin");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        using var response = await client.SendAsync(request);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(body.RootElement.GetProperty("totalCount").GetInt32() >= 1);
        Assert.All(
            body.RootElement.GetProperty("items").EnumerateArray(),
            item => Assert.Contains("Admin", item.GetProperty("roles").EnumerateArray().Select(role => role.GetString())));
    }

    private static async Task<string> LoginAdminAsync(HttpClient client, ApiTestFactory factory)
    {
        using var response = await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("auth").GetProperty("accessToken").GetString()!;
    }
}
