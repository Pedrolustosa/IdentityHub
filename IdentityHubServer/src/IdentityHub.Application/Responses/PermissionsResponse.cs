using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record PermissionsResponse(bool IsAdmin, IReadOnlyList<string> Permissions, IReadOnlyList<TemporaryGrantDto> TemporaryGrants);
