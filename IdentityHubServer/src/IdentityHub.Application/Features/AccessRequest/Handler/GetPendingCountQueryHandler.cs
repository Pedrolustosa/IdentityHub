using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.AccessRequest.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class GetPendingCountQueryHandler(IAccessRequestRepository requests, TimeProvider timeProvider)
    : IQueryHandler<GetPendingCountQuery, PendingCountResponse>
{
    public async Task<Result<PendingCountResponse>> HandleAsync(GetPendingCountQuery query, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var count = await requests.CountPendingAsync(
            AccessRequestRules.PendingCutoff(now, query.PendingExpirationHours), cancellationToken);

        return Result<PendingCountResponse>.Success(new PendingCountResponse(count));
    }
}
