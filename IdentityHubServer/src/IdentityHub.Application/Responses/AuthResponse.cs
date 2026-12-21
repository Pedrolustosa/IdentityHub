using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record AuthResponse(string AccessToken, DateTime ExpiresAt, UserDto User)
{
    public bool MustChangePassword => User.MustChangePassword;

    public static AuthResponse From(AuthTokens tokens) => new(tokens.AccessToken, tokens.ExpiresAt, tokens.User);
}
