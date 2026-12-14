using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IDashboardReader
{
    Task<int> CountUsersAsync(CancellationToken cancellationToken);
    Task<int?> CountInactiveUsersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<RoleCountDto>> CountUsersByRoleAsync(CancellationToken cancellationToken);
    Task<int?> CountTwoFactorEnabledAsync(CancellationToken cancellationToken);
    Task<int?> CountActiveSessionsAsync(DateTime now, CancellationToken cancellationToken);
    Task<int?> CountActiveApiKeysAsync(DateTime now, CancellationToken cancellationToken);
    Task<int?> CountPendingAccessRequestsAsync(DateTime now, CancellationToken cancellationToken);
    Task<int?> CountActiveTemporaryGrantsAsync(DateTime now, CancellationToken cancellationToken);
    Task<IReadOnlyList<DailyActivityDto>?> GetDailyActivityAsync(DateTime from, DateTime to, CancellationToken cancellationToken);
    Task<IReadOnlyList<FailedLoginDto>?> GetTopFailedLoginsAsync(DateTime from, DateTime to, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<RecentActivityDto>?> GetRecentActivityAsync(int take, CancellationToken cancellationToken);
}
