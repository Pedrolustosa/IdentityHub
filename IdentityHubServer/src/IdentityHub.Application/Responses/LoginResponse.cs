namespace IdentityHub.Application.Responses;

public record LoginResponse(bool RequiresTwoFactor, string? ChallengeToken, AuthResponse? Auth)
{
    public bool MustChangePassword => Auth?.MustChangePassword ?? false;

    public static LoginResponse From(LoginResult result) =>
        new(result.RequiresTwoFactor, result.ChallengeToken, result.Auth is { } auth ? AuthResponse.From(auth) : null);
}
