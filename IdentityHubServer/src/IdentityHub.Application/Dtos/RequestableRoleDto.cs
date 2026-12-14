namespace IdentityHub.Application.Dtos;

public record RequestableRoleDto(
    string Id,
    string Name,
    string? Description,
    int MaxGrantHours,
    IReadOnlyList<string> Permissions);
