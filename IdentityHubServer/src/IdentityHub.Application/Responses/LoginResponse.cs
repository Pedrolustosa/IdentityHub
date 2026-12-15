namespace IdentityHub.Application.Responses;

public record LoginResponse(bool RequiresTwoFactor, string? ChallengeToken, AuthResponse? Auth)
{
    public bool MustChangePassword => Auth?.MustChangePassword ?? false;

    public static LoginResponse Authenticated(AuthResponse auth) => new(false, null, auth);

    public static LoginResponse TwoFactorRequired(string challengeToken) => new(true, challengeToken, null);
}
