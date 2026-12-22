using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Dashboard.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.Extensions.Caching.Memory;

namespace IdentityHub.Application.Features.Dashboard.Handler;

public class GetDashboardQueryHandler(IDashboardReader reader, IMemoryCache cache, TimeProvider timeProvider)
    : IQueryHandler<GetDashboardQuery, DashboardResponse>
{
    public const string UnknownEmail = "unknown";
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(60);

    private const int TopFailedLoginsCount = 5;
    private const int RecentActivityCount = 10;

    public async Task<Result<DashboardResponse>> HandleAsync(GetDashboardQuery query, CancellationToken cancellationToken)
    {
        if (!DashboardPeriods.Allowed.Contains(query.Days))
        {
            return Result<DashboardResponse>.Failure(
                ErrorKind.Validation, $"'days' must be one of: {string.Join(", ", DashboardPeriods.Allowed)}.", ErrorCodes.InvalidDashboardPeriod);
        }

        var response = await cache.GetOrCreateAsync(
            CacheKey(query.Days),
            entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return BuildAsync(query.Days, cancellationToken);
            });

        return Result<DashboardResponse>.Success(response!);
    }

    public static string CacheKey(int days) => $"dashboard:{days}";

    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return UnknownEmail;
        }

        var trimmed = email.Trim();
        var at = trimmed.LastIndexOf('@');

        if (at <= 0 || at == trimmed.Length - 1)
        {
            var visible = trimmed.Length <= 2 ? trimmed[..1] : trimmed[..2];
            return $"{visible}***";
        }

        var local = trimmed[..at];
        var domain = trimmed[(at + 1)..];

        return $"{local[..Math.Min(2, local.Length)]}***@{domain}";
    }

    private async Task<DashboardResponse> BuildAsync(int days, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var firstDay = today.AddDays(-(days - 1));
        var from = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var totalUsers = await reader.CountUsersAsync(cancellationToken);
        var inactiveUsers = await reader.CountInactiveUsersAsync(cancellationToken);
        var byRole = await reader.CountUsersByRoleAsync(cancellationToken);
        var twoFactorEnabled = await reader.CountTwoFactorEnabledAsync(cancellationToken);
        var activeSessions = await reader.CountActiveSessionsAsync(now, cancellationToken);
        var activeApiKeys = await reader.CountActiveApiKeysAsync(now, cancellationToken);
        var pendingAccessRequests = await reader.CountPendingAccessRequestsAsync(now, cancellationToken);
        var activeTemporaryGrants = await reader.CountActiveTemporaryGrantsAsync(now, cancellationToken);
        var daily = await reader.GetDailyActivityAsync(from, now, cancellationToken);
        var failedLogins = await reader.GetTopFailedLoginsAsync(from, now, TopFailedLoginsCount + 1, cancellationToken);
        var recent = await reader.GetRecentActivityAsync(RecentActivityCount, cancellationToken);

        var series = daily is null ? null : FillDays(daily, firstDay, days);

        return new DashboardResponse
        {
            Days = days,
            GeneratedAt = now,
            Summary = new DashboardSummary
            {
                TotalUsers = totalUsers,
                ActiveUsers = inactiveUsers is null ? null : Math.Max(totalUsers - inactiveUsers.Value, 0),
                InactiveUsers = inactiveUsers,
                NewUsersInPeriod = series?.Sum(item => item.Registrations),
                TwoFactorEnabledPercent = twoFactorEnabled is null ? null : Percent(twoFactorEnabled.Value, totalUsers),
                ActiveSessions = activeSessions,
                ActiveApiKeys = activeApiKeys,
                PendingAccessRequests = pendingAccessRequests,
                ActiveTemporaryGrants = activeTemporaryGrants
            },
            UsersByRole = Roles.All
                .Select(role => new RoleCountDto(
                    role,
                    byRole.Where(item => string.Equals(item.Role, role, StringComparison.OrdinalIgnoreCase)).Sum(item => item.Count)))
                .ToList(),
            DailyActivity = series,
            TopFailedLogins = failedLogins is null ? null : MaskFailedLogins(failedLogins),
            RecentActivity = recent?
                .OrderByDescending(item => item.OccurredAt)
                .Take(RecentActivityCount)
                .ToList()
        };
    }

    private static IReadOnlyList<DailyActivityDto> FillDays(IReadOnlyList<DailyActivityDto> daily, DateOnly firstDay, int days)
    {
        var byDate = daily
            .GroupBy(item => item.Date)
            .ToDictionary(
                group => group.Key,
                group => new DailyActivityDto(
                    group.Key,
                    group.Sum(item => item.LoginSuccess),
                    group.Sum(item => item.LoginFailed),
                    group.Sum(item => item.Registrations)));

        return Enumerable.Range(0, days)
            .Select(offset => firstDay.AddDays(offset))
            .Select(date => byDate.TryGetValue(date, out var item) ? item : new DailyActivityDto(date, 0, 0, 0))
            .ToList();
    }

    private static IReadOnlyList<FailedLoginDto> MaskFailedLogins(IReadOnlyList<FailedLoginDto> failedLogins)
    {
        return failedLogins
            .GroupBy(item => string.IsNullOrWhiteSpace(item.Email) ? string.Empty : item.Email.Trim().ToLowerInvariant())
            .Select(group => new { Email = group.Key, Count = group.Sum(item => item.Count) })
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Email, StringComparer.Ordinal)
            .Take(TopFailedLoginsCount)
            .Select(item => new FailedLoginDto(MaskEmail(item.Email), item.Count))
            .ToList();
    }

    private static decimal Percent(int value, int total)
    {
        return total <= 0 ? 0m : Math.Round(value * 100m / total, 1, MidpointRounding.AwayFromZero);
    }
}
