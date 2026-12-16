namespace IdentityHub.Application.Features.Users.Query;

public record GetCurrentUserQuery(string UserId);

public record ListUsersQuery(string? Search, string? Role, bool? IsActive, int Page, int PageSize);

public record GetAvatarQuery(string UserId);
