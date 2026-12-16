using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Operations.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Operations.Handler;

public class GetHealthQueryHandler(IReadinessReporter readiness) : IQueryHandler<GetHealthQuery, HealthReportResponse>
{
    public async Task<Result<HealthReportResponse>> HandleAsync(GetHealthQuery query, CancellationToken cancellationToken)
    {
        return Result<HealthReportResponse>.Success(await readiness.GetAsync(cancellationToken));
    }
}
