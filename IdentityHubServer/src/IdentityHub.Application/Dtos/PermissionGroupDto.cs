namespace IdentityHub.Application.Dtos;

public record PermissionGroupDto(string Resource, IReadOnlyList<string> Permissions, IReadOnlyList<string> Sensitive);
