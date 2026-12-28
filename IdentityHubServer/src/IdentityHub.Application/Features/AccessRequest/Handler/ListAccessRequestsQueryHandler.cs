using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class ListAccessRequestsQueryHandler(
    IAccessRequestRepository requests,
    IRoleService roleService,
    TimeProvider timeProvider) : IQueryHandler<ListAccessRequestsQuery, PagedResponse<AccessRequestDto>>
{
    public const int MaxPageSize = 50;

    public async Task<Result<PagedResponse<AccessRequestDto>>> HandleAsync(
        ListAccessRequestsQuery query, CancellationToken cancellationToken)
    {
        if (query.Page is < 1 or > Paging.MaxPage || query.PageSize is < 1 or > MaxPageSize)
        {
            return Result<PagedResponse<AccessRequestDto>>.Failure(ErrorKind.Validation, "Invalid page.", ErrorCodes.InvalidPage);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var page = await requests.ListAsync(
            string.IsNullOrWhiteSpace(query.Status) ? null : query.Status.Trim(),
            string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            string.IsNullOrWhiteSpace(query.RoleId) ? null : query.RoleId.Trim(),
            now,
            AccessRequestRules.PendingCutoff(now, query.PendingExpirationHours),
            query.Page,
            query.PageSize,
            cancellationToken);

        var roles = (await roleService.ListRolesAsync(cancellationToken)).ToDictionary(role => role.Id);

        var items = page.Items
            .Select(item => AccessRequestRules.ToDto(
                item,
                now,
                query.PendingExpirationHours,
                roles.TryGetValue(item.RoleId, out var role) ? role.Permissions : []))
            .ToList();

        return Result<PagedResponse<AccessRequestDto>>.Success(
            new PagedResponse<AccessRequestDto>(items, page.Page, page.PageSize, page.TotalCount, page.TotalPages));
    }
}
