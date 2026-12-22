using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Persistence;

public class DashboardReader(
    AppDbContext context, UserManager<ApplicationUser> userManager, IOptions<AccessRequestSettings> accessRequestOptions)
    : IDashboardReader
{
    public async Task<int?> CountPendingAccessRequestsAsync(DateTime now, CancellationToken cancellationToken)
    {
        var cutoff = now.AddHours(-accessRequestOptions.Value.PendingExpirationHours);

        return await context.AccessRequests
            .CountAsync(item => item.Status == AccessRequestStatus.Pending && item.CreatedAt > cutoff, cancellationToken);
    }

    public async Task<int?> CountActiveTemporaryGrantsAsync(DateTime now, CancellationToken cancellationToken)
    {
        return await context.AccessRequests
            .CountAsync(item => item.Status == AccessRequestStatus.Approved
                && item.GrantStartsAt <= now
                && item.GrantExpiresAt > now, cancellationToken);
    }

    public Task<int> CountUsersAsync(CancellationToken cancellationToken)
    {
        return userManager.Users.CountAsync(cancellationToken);
    }

    public async Task<int?> CountInactiveUsersAsync(CancellationToken cancellationToken)
    {
        return await userManager.Users
            .CountAsync(user => user.LockoutEnd == IdentityService.DeactivatedUntil, cancellationToken);
    }

    public async Task<IReadOnlyList<RoleCountDto>> CountUsersByRoleAsync(CancellationToken cancellationToken)
    {
        return await context.UserRoles
            .Join(context.Roles, userRole => userRole.RoleId, role => role.Id, (userRole, role) => role.Name)
            .GroupBy(name => name)
            .Select(group => new RoleCountDto(group.Key ?? string.Empty, group.Count()))
            .ToListAsync(cancellationToken);
    }

    public async Task<int?> CountTwoFactorEnabledAsync(CancellationToken cancellationToken)
    {
        return await userManager.Users.CountAsync(user => user.TwoFactorEnabled, cancellationToken);
    }

    public async Task<int?> CountActiveSessionsAsync(DateTime now, CancellationToken cancellationToken)
    {
        return await context.RefreshTokens
            .Where(token => token.RevokedAt == null && token.ExpiresAt > now)
            .Select(token => token.SessionId)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    public async Task<int?> CountActiveApiKeysAsync(DateTime now, CancellationToken cancellationToken)
    {
        return await context.ApiKeys
            .CountAsync(key => key.RevokedAt == null && (key.ExpiresAt == null || key.ExpiresAt > now), cancellationToken);
    }

    public async Task<IReadOnlyList<DailyActivityDto>?> GetDailyActivityAsync(
        DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var rows = await context.AuditLogs
            .Where(log => log.OccurredAt >= from && log.OccurredAt <= to
                && (log.Action == AuditAction.LoginSuccess
                    || log.Action == AuditAction.LoginFailed
                    || log.Action == AuditAction.Register))
            .GroupBy(log => log.OccurredAt.Date)
            .Select(group => new
            {
                Date = group.Key,
                LoginSuccess = group.Count(log => log.Action == AuditAction.LoginSuccess),
                LoginFailed = group.Count(log => log.Action == AuditAction.LoginFailed),
                Registrations = group.Count(log => log.Action == AuditAction.Register)
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new DailyActivityDto(
                DateOnly.FromDateTime(row.Date), row.LoginSuccess, row.LoginFailed, row.Registrations))
            .ToList();
    }

    public async Task<IReadOnlyList<FailedLoginDto>?> GetTopFailedLoginsAsync(
        DateTime from, DateTime to, int take, CancellationToken cancellationToken)
    {
        var rows = await context.AuditLogs
            .Where(log => log.Action == AuditAction.LoginFailed && log.OccurredAt >= from && log.OccurredAt <= to)
            .GroupBy(log => (log.ActorEmail ?? string.Empty).Trim().ToLower())
            .Select(group => new { Email = group.Key, Count = group.Count() })
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Email)
            .Take(take)
            .ToListAsync(cancellationToken);

        return rows.Select(row => new FailedLoginDto(row.Email, row.Count)).ToList();
    }

    public async Task<IReadOnlyList<RecentActivityDto>?> GetRecentActivityAsync(int take, CancellationToken cancellationToken)
    {
        var rows = await context.AuditLogs
            .Where(log => log.Action != AuditAction.TokenRefreshed && log.Action != AuditAction.TokenRejected)
            .OrderByDescending(log => log.OccurredAt)
            .ThenByDescending(log => log.Sequence)
            .Take(take)
            .Select(log => new { log.OccurredAt, log.Action, log.ActorEmail, log.Succeeded })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new RecentActivityDto(
                DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc), row.Action, row.ActorEmail, row.Succeeded))
            .ToList();
    }
}
