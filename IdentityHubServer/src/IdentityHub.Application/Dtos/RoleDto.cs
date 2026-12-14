namespace IdentityHub.Application.Dtos;

public record RoleDto(
    string Id,
    string Name,
    string? Description,
    bool IsSystem,
    int UserCount,
    IReadOnlyList<string> Permissions,
    bool IsRequestable = false,
    int? MaxGrantHours = null,
    bool CanBeRequestable = false);
