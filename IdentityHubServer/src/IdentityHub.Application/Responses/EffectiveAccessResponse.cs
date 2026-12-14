using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record EffectiveAccessResponse(
    string UserId,
    string FullName,
    string Email,
    bool IsActive,
    bool IsAdmin,
    IReadOnlyList<string> Roles,
    IReadOnlyList<EffectivePermissionDto> Permissions,
    IReadOnlyList<TemporaryGrantDto>? TemporaryGrants = null);
