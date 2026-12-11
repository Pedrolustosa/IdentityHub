namespace IdentityHub.Application.Dtos;

public record PermissionHolderDto(string UserId, string FullName, string Email, IReadOnlyList<string> ViaRoles, bool IsActive);
