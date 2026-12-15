using System.Net;
using System.Text.Json;

namespace IdentityHub.Tests;

public class RegistrationTests
{
    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, object role) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/register", new
        {
            fullName = "New User",
            email = $"{Guid.NewGuid():N}@identityhub.test",
            password = TestSecrets.NewPassword(),
            role
        });

    [Theory]
    [InlineData("Admin")]
    [InlineData("admin")]
    [InlineData("Unknown")]
    public async Task Register_WithARoleOutsideTheList_IsForbidden(string role)
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        var response = await RegisterAsync(client, role);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("role_not_allowed", (await ApiTestFactory.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Register_WithTheNumericAdminValue_CreatesNoAccount()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(client, 1)).StatusCode);
    }

    [Fact]
    public async Task Register_WithUser_Succeeds()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        var response = await RegisterAsync(client, "User");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = await ApiTestFactory.ReadAsync(response);
        Assert.Equal("User", Assert.Single(user.GetProperty("roles").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task RegistrationRoles_ReturnsOnlyTheConfiguredList()
    {
        using var defaults = new ApiTestFactory();
        using var configured = new ApiTestFactory(overrides: new()
        {
            ["Registration:SelfAssignableRoles:0"] = "User",
            ["Registration:SelfAssignableRoles:1"] = "Partner"
        });

        Assert.Equal(["User"], await ReadRolesAsync(defaults));
        Assert.Equal(["User", "Partner"], await ReadRolesAsync(configured));
    }

    private static async Task<string[]> ReadRolesAsync(ApiTestFactory factory)
    {
        using var client = factory.CreateHttpsClient();
        return JsonSerializer.Deserialize<string[]>(await client.GetStringAsync("/api/auth/registration-roles"))!;
    }
}
