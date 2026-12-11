namespace IdentityHub.Application.Responses;

public record PermissionsResponse(bool IsAdmin, IReadOnlyList<string> Permissions);
