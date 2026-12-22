using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Audit.Handler;

public class ListAuditLogsQueryHandler(IAuditLogRepository auditLogs, TimeProvider timeProvider)
    : IQueryHandler<ListAuditLogsQuery, PagedResponse<AuditLogDto>>
{
    public async Task<Result<PagedResponse<AuditLogDto>>> HandleAsync(
        ListAuditLogsQuery query, CancellationToken cancellationToken)
    {
        var to = ToUtc(query.To);
        var from = ToUtc(query.From);

        if (from is null && !string.IsNullOrWhiteSpace(query.Search))
        {
            from = (to ?? timeProvider.GetUtcNow().UtcDateTime).AddDays(-query.SearchDefaultWindowDays);
        }

        var page = await auditLogs.ListAsync(
            query.Search,
            query.Action,
            query.Succeeded,
            from,
            to,
            query.Page,
            query.PageSize,
            cancellationToken);

        return Result<PagedResponse<AuditLogDto>>.Success(page);
    }

    private static DateTime? ToUtc(DateTime? value)
    {
        return value?.Kind switch
        {
            null => null,
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value.Value, DateTimeKind.Utc),
            _ => value.Value.ToUniversalTime()
        };
    }
}
