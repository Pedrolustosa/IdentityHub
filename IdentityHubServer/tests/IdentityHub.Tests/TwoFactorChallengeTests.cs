using System.Net;
using System.Text.Json.Nodes;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Tests;

public sealed class TwoFactorChallengeTests : IDisposable
{
    private readonly TwoFactorTestHost host = new();

    public void Dispose() => host.Dispose();

    private async Task<(HttpStatusCode Status, string Body, string Headers)> CompleteAsync(string challengeToken, string code)
    {
        using var response = await host.SendAsync("/api/auth/login/two-factor", new { challengeToken, code });
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        body.Remove("correlationId");
        body.Remove("traceId");
        var headers = string.Join('|', response.Headers.Select(header => header.Key).Order(StringComparer.Ordinal));

        return (response.StatusCode, body.ToJsonString(), headers);
    }

    [Fact]
    public async Task UnchangedAccount_CompletesTheSignIn()
    {
        var (_, _, sharedKey) = await host.CreateUserWithTwoFactorAsync();

        var completed = await CompleteAsync(await host.ChallengeAsync(), host.NextCode(sharedKey));

        Assert.Equal(HttpStatusCode.OK, completed.Status);
        Assert.Contains("accessToken", completed.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("deactivated")]
    [InlineData("reactivated")]
    [InlineData("two_factor_reset")]
    [InlineData("role")]
    public async Task AccountChangedAfterTheChallenge_AnswersLikeAnInvalidChallenge(string change)
    {
        var (userId, token, sharedKey) = await host.CreateUserWithTwoFactorAsync();
        var admin = await host.AdminTokenAsync();
        var challenge = await host.ChallengeAsync();
        var newPassword = TestSecrets.NewPassword();

        switch (change)
        {
            case "password":
                await host.SendOkAsync(
                    HttpMethod.Post, "/api/auth/change-password",
                    new { currentPassword = host.Password, newPassword, confirmNewPassword = newPassword }, token);
                break;
            case "deactivated":
                await host.SendOkAsync(HttpMethod.Patch, $"/api/users/{userId}/status", new { isActive = false }, admin);
                break;
            case "reactivated":
                await host.SendOkAsync(HttpMethod.Patch, $"/api/users/{userId}/status", new { isActive = false }, admin);
                await host.SendOkAsync(HttpMethod.Patch, $"/api/users/{userId}/status", new { isActive = true }, admin);
                break;
            case "two_factor_reset":
                await host.SendOkAsync(
                    HttpMethod.Delete, $"/api/users/{userId}/two-factor", new { password = host.AdminPassword }, admin);
                break;
            case "role":
                await host.SendOkAsync(HttpMethod.Post, $"/api/users/{userId}/roles", new { role = Roles.Admin }, admin);
                break;
        }

        var invalid = await CompleteAsync("not-a-challenge", host.NextCode(sharedKey));
        var tampered = await CompleteAsync(
            TestTokens.WithPayload(challenge, payload => payload["tv"] = payload["tv"]!.GetValue<int>() + 1),
            host.NextCode(sharedKey));
        var outdated = await CompleteAsync(challenge, host.NextCode(sharedKey));

        Assert.Equal(HttpStatusCode.Unauthorized, invalid.Status);
        Assert.Contains(ErrorCodes.InvalidChallenge, invalid.Body, StringComparison.Ordinal);
        Assert.Equal(invalid, outdated);
        Assert.Equal(invalid, tampered);
    }
}
