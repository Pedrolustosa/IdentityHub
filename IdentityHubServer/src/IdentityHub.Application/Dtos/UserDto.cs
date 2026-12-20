using System.Text.Json.Serialization;

namespace IdentityHub.Application.Dtos;

public record UserDto(
    string Id,
    string FullName,
    string Email,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    bool TwoFactorEnabled = false,
    bool HasAvatar = false,
    long? AvatarVersion = null,
    [property: JsonIgnore] bool MustChangePassword = false,
    [property: JsonIgnore] int TokenVersion = 0,
    [property: JsonIgnore] bool EmailConfirmed = false);
