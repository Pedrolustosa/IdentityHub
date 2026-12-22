namespace IdentityHub.Application.Dtos;

public record UserListItemDto(
    string Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool HasAvatar = false,
    long? AvatarVersion = null,
    bool TwoFactorEnabled = false);
