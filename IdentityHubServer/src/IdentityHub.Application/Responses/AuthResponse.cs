using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record AuthResponse(string AccessToken, string RefreshToken, DateTime ExpiresAt, UserDto User)
{
    public bool MustChangePassword => User.MustChangePassword;
}
