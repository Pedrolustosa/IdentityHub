namespace IdentityHub.Application.Dtos;

public record PermissionAccessSourceDto(
    string Type,
    string? RoleName,
    Guid? RequestId,
    DateTime? ExpiresAt);

public record PermissionHolderDto(
    string UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> ViaRoles,
    bool IsActive,
    IReadOnlyList<PermissionAccessSourceDto> Sources);
