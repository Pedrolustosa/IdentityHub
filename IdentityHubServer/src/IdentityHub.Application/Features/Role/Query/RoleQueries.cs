namespace IdentityHub.Application.Features.Role.Query;

public record ListRolesQuery;

public record ListPermissionsQuery;

public record GetMyPermissionsQuery(string UserId, IReadOnlyList<string> Roles);
