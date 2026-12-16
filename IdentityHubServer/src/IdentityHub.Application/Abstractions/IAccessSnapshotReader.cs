using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IAccessSnapshotReader
{
    Task<IReadOnlyList<AccessRole>> LoadRolesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AccessUser>> LoadUsersAsync(IEnumerable<string> userIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> GetUserIdsByRoleAsync(string roleName, int limit, CancellationToken cancellationToken);

    Task<AccessUser?> FindUserAsync(string userId, CancellationToken cancellationToken);

    Task<PagedResponse<AccessUser>> ListUsersInRolesAsync(
        IReadOnlyCollection<string> roleNames, int page, int pageSize, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListPermissionCandidateIdsAsync(
        IReadOnlyCollection<string> grantingRoleNames, CancellationToken cancellationToken);
}
