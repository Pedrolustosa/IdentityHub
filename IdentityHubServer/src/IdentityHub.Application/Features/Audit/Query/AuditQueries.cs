using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Audit.Query;

public record ListAuditLogsQuery(
    string? Search,
    AuditAction? Action,
    bool? Succeeded,
    DateTime? From,
    DateTime? To,
    int Page,
    int PageSize,
    int SearchDefaultWindowDays);

public record ListAuditActionsQuery;

public record GetAuditStatusQuery;
