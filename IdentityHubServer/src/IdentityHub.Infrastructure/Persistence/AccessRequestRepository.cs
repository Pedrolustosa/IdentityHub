using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class AccessRequestRepository(AppDbContext context) : IAccessRequestRepository
{
    public const string ActiveFilter = "Active";
    public const string HistoryFilter = "History";

    public async Task<AccessRequestOpening> TryOpenAsync(
        AccessRequest request, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var overdue = await Expirable(now, pendingCutoff)
            .Where(item => item.RequesterId == request.RequesterId && item.RoleId == request.RoleId)
            .ToListAsync(cancellationToken);

        var expired = new List<AccessRequest>(overdue.Count);

        foreach (var item in overdue)
        {
            if (await ExpireAsync(item, now, cancellationToken))
            {
                expired.Add(item);
            }
        }

        context.AccessRequests.Add(request);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueViolation.Matches(exception))
        {
            context.Entry(request).State = EntityState.Detached;

            return new AccessRequestOpening(false, []);
        }

        await transaction.CommitAsync(cancellationToken);

        return new AccessRequestOpening(true, expired);
    }

    public Task<AccessRequest?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.AccessRequests.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<AccessRequest>> ListByRequesterAsync(string requesterId, CancellationToken cancellationToken)
    {
        return await context.AccessRequests
            .AsNoTracking()
            .Where(item => item.RequesterId == requesterId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResponse<AccessRequest>> ListAsync(
        string? status, string? search, string? roleId, DateTime now, DateTime pendingCutoff, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        var query = Filter(context.AccessRequests.AsNoTracking(), status, now, pendingCutoff);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.RequesterEmail.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(roleId))
        {
            query = query.Where(item => item.RoleId == roleId);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var ordered = status == AccessRequestStatus.Pending.ToString()
            ? query.OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            : status == ActiveFilter
                ? query.OrderBy(item => item.GrantExpiresAt).ThenBy(item => item.Id)
                : query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id);

        var items = await ordered
            .Skip(Paging.Offset(page, pageSize))
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResponse<AccessRequest>(items, page, pageSize, totalCount, totalPages);
    }

    public Task<int> CountPendingAsync(DateTime pendingCutoff, CancellationToken cancellationToken)
    {
        return OpenPending(context.AccessRequests, pendingCutoff).CountAsync(cancellationToken);
    }

    public Task<int> CountPendingByRequesterAsync(string requesterId, DateTime pendingCutoff, CancellationToken cancellationToken)
    {
        return OpenPending(context.AccessRequests, pendingCutoff)
            .CountAsync(item => item.RequesterId == requesterId, cancellationToken);
    }

    public Task<bool> HasOpenAsync(
        string requesterId, string roleId, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken)
    {
        return Open(requesterId, now, pendingCutoff).AnyAsync(item => item.RoleId == roleId, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListOpenRoleIdsAsync(
        string requesterId, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken)
    {
        return await Open(requesterId, now, pendingCutoff)
            .Select(item => item.RoleId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AccessRequest>> ListExpirableAsync(
        DateTime now, DateTime pendingCutoff, int take, CancellationToken cancellationToken)
    {
        return await Expirable(now, pendingCutoff)
            .OrderBy(item => item.CreatedAt)
            .ThenBy(item => item.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> TryExpireAsync(AccessRequest request, DateTime now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        if (!await ExpireAsync(request, now, cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            foreach (var entry in exception.Entries)
            {
                await entry.ReloadAsync(cancellationToken);
            }

            return false;
        }
    }

    private async Task<bool> ExpireAsync(AccessRequest request, DateTime now, CancellationToken cancellationToken)
    {
        var expected = request.Status;
        var endedAt = expected == AccessRequestStatus.Approved ? request.GrantExpiresAt!.Value : now;

        var updated = await context.AccessRequests
            .Where(item => item.Id == request.Id && item.Status == expected)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Status, AccessRequestStatus.Expired)
                .SetProperty(item => item.EndedAt, endedAt),
                cancellationToken);

        if (updated != 1)
        {
            return false;
        }

        if (expected == AccessRequestStatus.Approved)
        {
            await TokenVersionService.IncrementAsync(context, user => user.Id == request.RequesterId, cancellationToken);
        }

        return true;
    }

    private IQueryable<AccessRequest> Expirable(DateTime now, DateTime pendingCutoff)
    {
        return context.AccessRequests
            .AsNoTracking()
            .Where(item =>
                (item.Status == AccessRequestStatus.Pending && item.CreatedAt <= pendingCutoff)
                || (item.Status == AccessRequestStatus.Approved && item.GrantExpiresAt != null && item.GrantExpiresAt <= now));
    }

    private static IQueryable<AccessRequest> Filter(
        IQueryable<AccessRequest> query, string? status, DateTime now, DateTime pendingCutoff)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return query;
        }

        if (status == ActiveFilter)
        {
            return Active(query, now);
        }

        if (status == HistoryFilter)
        {
            return query.Where(item =>
                !(item.Status == AccessRequestStatus.Pending && item.CreatedAt > pendingCutoff)
                && !(item.Status == AccessRequestStatus.Approved && item.GrantExpiresAt > now));
        }

        if (!Enum.TryParse<AccessRequestStatus>(status, out var parsed))
        {
            return query.Where(_ => false);
        }

        return parsed switch
        {
            AccessRequestStatus.Pending => OpenPending(query, pendingCutoff),
            AccessRequestStatus.Approved => query.Where(item => item.Status == AccessRequestStatus.Approved),
            AccessRequestStatus.Expired => query.Where(item =>
                item.Status == AccessRequestStatus.Expired
                || (item.Status == AccessRequestStatus.Pending && item.CreatedAt <= pendingCutoff)
                || (item.Status == AccessRequestStatus.Approved && item.GrantExpiresAt <= now)),
            _ => query.Where(item => item.Status == parsed)
        };
    }

    private static IQueryable<AccessRequest> OpenPending(IQueryable<AccessRequest> query, DateTime pendingCutoff)
    {
        return query.Where(item => item.Status == AccessRequestStatus.Pending && item.CreatedAt > pendingCutoff);
    }

    private static IQueryable<AccessRequest> Active(IQueryable<AccessRequest> query, DateTime now)
    {
        return query.Where(item =>
            item.Status == AccessRequestStatus.Approved
            && item.GrantStartsAt <= now
            && item.GrantExpiresAt > now);
    }

    private IQueryable<AccessRequest> Open(string requesterId, DateTime now, DateTime pendingCutoff)
    {
        return context.AccessRequests.Where(item =>
            item.RequesterId == requesterId
            && ((item.Status == AccessRequestStatus.Pending && item.CreatedAt > pendingCutoff)
                || (item.Status == AccessRequestStatus.Approved && item.GrantStartsAt <= now && item.GrantExpiresAt > now)));
    }
}
