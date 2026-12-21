namespace IdentityHub.Application.Responses;

public record LoginResult(bool RequiresTwoFactor, string? ChallengeToken, AuthTokens? Auth)
{
    public static LoginResult Authenticated(AuthTokens auth) => new(false, null, auth);

    public static LoginResult TwoFactorRequired(string challengeToken) => new(true, challengeToken, null);
}
