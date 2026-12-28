using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

public sealed class JwtKeyRotationTests : IDisposable
{
    private readonly TemporaryFolder folder = new();
    private readonly CapturingLoggerProvider logs = new();
    private readonly string password = TestSecrets.NewPassword();
    private readonly string oldKey = TestSecrets.NewJwtKey();
    private readonly string newKey = TestSecrets.NewJwtKey();
    private readonly string integrityKey = TestSecrets.NewJwtKey();

    public void Dispose() => folder.Dispose();

    private ApiTestFactory Start(string keyId, string key, bool keepsOldKey = false)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={folder.Combine("test.db")}",
            ["SeedAdmin:Password"] = password,
            ["SeedAdmin:RequirePasswordChange"] = "false",
            ["Audit:IntegrityKey"] = integrityKey,
            ["Jwt:KeyId"] = keyId,
            ["Jwt:Key"] = key
        };

        if (keepsOldKey)
        {
            settings["Jwt:PreviousKeys:0:KeyId"] = "k1";
            settings["Jwt:PreviousKeys:0:Key"] = oldKey;
        }

        return new ApiTestFactory(
            overrides: settings, configure: services => services.AddSingleton<ILoggerProvider>(logs));
    }

    private async Task<string> LoginAsync(HttpClient client) =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, TestSecrets.AdminEmail, password)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    private static async Task<(HttpStatusCode Status, string Content)> ProfileAsync(HttpClient client, string token)
    {
        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/users/me", token: token);

        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static string Resign(string token, string key, string keyId)
    {
        var original = new JwtSecurityTokenHandler().ReadJwtToken(token);
        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)) { KeyId = keyId };

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            original.Issuer, original.Audiences.Single(),
            original.Claims.Where(claim => claim.Type is not ("iss" or "aud" or "exp" or "nbf" or "iat")),
            original.ValidFrom == default ? null : original.ValidFrom, original.ValidTo,
            new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)));
    }

    private static string WithoutIds(string content)
    {
        if (content.Length == 0)
        {
            return content;
        }

        using var json = JsonDocument.Parse(content);

        return string.Join(
            '|',
            json.RootElement.EnumerateObject()
                .Where(item => item.Name is not ("correlationId" or "traceId"))
                .Select(item => $"{item.Name}={item.Value}"));
    }

    [Fact]
    public async Task Rotation_KeepsOldTokensUntilThePreviousKeyIsRemoved()
    {
        string oldToken;
        string newToken;

        using (var before = Start("k1", oldKey))
        using (var client = before.CreateHttpsClient())
        {
            oldToken = await LoginAsync(client);
            Assert.Equal("k1", new JwtSecurityTokenHandler().ReadJwtToken(oldToken).Header.Kid);
        }

        using (var during = Start("k2", newKey, keepsOldKey: true))
        using (var client = during.CreateHttpsClient())
        {
            newToken = await LoginAsync(client);

            Assert.Equal("k2", new JwtSecurityTokenHandler().ReadJwtToken(newToken).Header.Kid);
            Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(client, oldToken)).Status);
            Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(client, newToken)).Status);
        }

        using var after = Start("k2", newKey);
        using var lastClient = after.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(lastClient, newToken)).Status);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(lastClient, Resign(newToken, newKey, "k2"))).Status);

        var bodies = new List<string>();

        foreach (var token in new[] { oldToken, Resign(newToken, newKey, "k9"), Resign(newToken, oldKey, "k2") })
        {
            var (status, content) = await ProfileAsync(lastClient, token);
            Assert.Equal(HttpStatusCode.Unauthorized, status);
            bodies.Add(WithoutIds(content));
        }

        Assert.Single(bodies.Distinct());
        Assert.DoesNotContain(
            logs.Logs,
            log => new[] { oldKey, newKey, integrityKey, oldToken, newToken, password }
                .Any(secret => $"{log.Message} {log.Exception}".Contains(secret)));
    }

    [Fact]
    public async Task OnlyHs256WithAKnownKeyIdIsAccepted()
    {
        var activeKey = TestSecrets.NewJwtKey() + TestSecrets.NewJwtKey();
        using var factory = Start("k2", activeKey, keepsOldKey: true);
        using var client = factory.CreateHttpsClient();
        var token = await LoginAsync(client);

        string[] accepted =
        [
            token,
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, "k2", activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, "k1", oldKey)
        ];
        string[] rejected =
        [
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha512, "k2", activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha384, "k2", activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, null, activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, string.Empty, activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, null, oldKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, "k9", activeKey),
            TestTokens.Forge(token, SecurityAlgorithms.HmacSha256, "k2", oldKey),
            TestTokens.Forge(token, SecurityAlgorithms.None, "k2", null),
            TestTokens.Forge(token, SecurityAlgorithms.None, null, null)
        ];

        foreach (var item in accepted)
        {
            Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(client, item)).Status);
        }

        var bodies = new List<string>();

        foreach (var item in rejected)
        {
            var (status, content) = await ProfileAsync(client, item);
            Assert.Equal(HttpStatusCode.Unauthorized, status);
            bodies.Add(WithoutIds(content));
        }

        Assert.Single(bodies.Distinct());
    }
}
