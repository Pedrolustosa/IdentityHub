namespace IdentityHub.Application.Dtos;

public record AffectedUserDto(
    string UserId,
    string FullName,
    string Email,
    IReadOnlyList<string> RolesBefore,
    IReadOnlyList<string> RolesAfter,
    IReadOnlyList<string> Gained,
    IReadOnlyList<string> Lost);
