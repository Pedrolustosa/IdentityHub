namespace IdentityHub.Application.Features.AccessRequest.Query;

public record ListRequestableRolesQuery(string UserId, int PendingExpirationHours);

public record ListMyAccessRequestsQuery(string UserId, int PendingExpirationHours);

public record ListAccessRequestsQuery(
    string? Status,
    string? Search,
    string? RoleId,
    int Page,
    int PageSize,
    int PendingExpirationHours);

public record GetPendingCountQuery(int PendingExpirationHours);
