namespace IdentityHub.Application.Dtos;

public record UserDto(
    string Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    bool TwoFactorEnabled = false);
