using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Audit.Handler;

public class GetAuditStatusQueryHandler(IAuditHealth health) : IQueryHandler<GetAuditStatusQuery, AuditStatusResponse>
{
    public Task<Result<AuditStatusResponse>> HandleAsync(GetAuditStatusQuery query, CancellationToken cancellationToken)
    {
        return Task.FromResult(Result<AuditStatusResponse>.Success(health.GetStatus()));
    }
}
