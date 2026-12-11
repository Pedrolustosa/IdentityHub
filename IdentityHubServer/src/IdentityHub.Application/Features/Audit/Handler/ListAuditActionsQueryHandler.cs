using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Audit.Handler;

public class ListAuditActionsQueryHandler : IQueryHandler<ListAuditActionsQuery, IReadOnlyList<string>>
{
    public Task<Result<IReadOnlyList<string>>> HandleAsync(ListAuditActionsQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> actions = Enum.GetNames<AuditAction>();
        return Task.FromResult(Result<IReadOnlyList<string>>.Success(actions));
    }
}
