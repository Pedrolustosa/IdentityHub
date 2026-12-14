using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Query;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class ListMyAccessRequestsQueryHandler(IAccessRequestRepository requests, TimeProvider timeProvider)
    : IQueryHandler<ListMyAccessRequestsQuery, IReadOnlyList<AccessRequestDto>>
{
    public async Task<Result<IReadOnlyList<AccessRequestDto>>> HandleAsync(
        ListMyAccessRequestsQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var items = await requests.ListByRequesterAsync(query.UserId, cancellationToken);

        IReadOnlyList<AccessRequestDto> mapped = items
            .Select(item => AccessRequestRules.ToDto(item, now, query.PendingExpirationHours))
            .ToList();

        return Result<IReadOnlyList<AccessRequestDto>>.Success(mapped);
    }
}
