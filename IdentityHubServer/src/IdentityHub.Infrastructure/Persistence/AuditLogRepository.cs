using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class AuditLogRepository(AppDbContext context) : IAuditLogRepository
{
    public async Task<PagedResponse<AuditLogDto>> ListAsync(
        string? search,
        AuditAction? action,
        bool? succeeded,
        DateTime? from,
        DateTime? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? actorEmail = null)
    {
        var query = context.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(log =>
                (log.ActorEmail != null && log.ActorEmail.ToLower().Contains(term))
                || (log.TargetEmail != null && log.TargetEmail.ToLower().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(actorEmail))
        {
            var actor = actorEmail.Trim().ToLower();
            query = query.Where(log => log.ActorEmail != null && log.ActorEmail.ToLower() == actor);
        }

        if (action is not null)
        {
            query = query.Where(log => log.Action == action);
        }

        if (succeeded is not null)
        {
            query = query.Where(log => log.Succeeded == succeeded);
        }

        if (from is not null)
        {
            query = query.Where(log => log.OccurredAt >= from);
        }

        if (to is not null)
        {
            query = query.Where(log => log.OccurredAt <= to);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var logs = await query
            .OrderByDescending(log => log.OccurredAt)
            .ThenByDescending(log => log.Sequence)
            .Skip(Paging.Offset(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = logs
            .Select(log => new AuditLogDto(
                log.Id,
                DateTime.SpecifyKind(log.OccurredAt, DateTimeKind.Utc),
                log.Action,
                log.ActorEmail,
                log.TargetEmail,
                log.IpAddress,
                log.UserAgent,
                log.Details,
                log.Succeeded,
                log.Sequence,
                log.Hash))
            .ToList();

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResponse<AuditLogDto>(items, page, pageSize, totalCount, totalPages);
    }
}
