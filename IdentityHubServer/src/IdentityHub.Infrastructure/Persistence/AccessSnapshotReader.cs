using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class AccessSnapshotReader(
    AppDbContext context,
    RoleManager<ApplicationRole> roleManager,
    UserManager<ApplicationUser> userManager,
    TimeProvider timeProvider)
    : IAccessSnapshotReader
{
    public async Task<IReadOnlyList<AccessRole>> LoadRolesAsync(CancellationToken cancellationToken)
    {
        var roles = await roleManager.Roles
            .AsNoTracking()
            .Select(role => new { role.Id, role.Name, role.IsSystem })
            .ToListAsync(cancellationToken);

        var permissions = await context.RolePermissions
            .AsNoTracking()
            .Select(item => new { item.RoleId, item.Permission })
            .ToListAsync(cancellationToken);

        return roles
            .Where(role => role.Name is not null)
            .Select(role => new AccessRole(
                role.Name!,
                role.IsSystem,
                permissions.Where(item => item.RoleId == role.Id).Select(item => item.Permission).ToHashSet(StringComparer.Ordinal)))
            .ToList();
    }

    public async Task<IReadOnlyList<AccessUser>> LoadUsersAsync(
        IEnumerable<string> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        var users = await userManager.Users
            .AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .Select(user => new { user.Id, user.FullName, user.Email, user.LockoutEnd })
            .ToListAsync(cancellationToken);

        var roles = await context.UserRoles
            .AsNoTracking()
            .Where(userRole => ids.Contains(userRole.UserId))
            .Join(context.Roles, userRole => userRole.RoleId, role => role.Id,
                (userRole, role) => new { userRole.UserId, role.Name })
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;

        var grants = await context.AccessRequests
            .AsNoTracking()
            .Where(item => ids.Contains(item.RequesterId)
                && item.Status == AccessRequestStatus.Approved
                && item.GrantStartsAt <= now
                && item.GrantExpiresAt > now)
            .Join(context.Roles, item => item.RoleId, role => role.Id,
                (item, role) => new
                {
                    item.RequesterId,
                    item.Id,
                    role.Name,
                    ExpiresAt = item.GrantExpiresAt!.Value
                })
            .ToListAsync(cancellationToken);

        return users
            .Select(user => new AccessUser(
                user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                user.LockoutEnd != IdentityService.DeactivatedUntil,
                roles
                    .Where(item => item.UserId == user.Id && item.Name is not null)
                    .Select(item => item.Name!)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase),
                grants
                    .Where(item => item.RequesterId == user.Id && item.Name is not null)
                    .Select(item => new AccessTemporaryGrant(
                        item.Name!,
                        DateTime.SpecifyKind(item.ExpiresAt, DateTimeKind.Utc),
                        item.Id))
                    .ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<string>> GetUserIdsByRoleAsync(
        string roleName, int limit, CancellationToken cancellationToken)
    {
        var normalized = roleManager.NormalizeKey(roleName.Trim());

        return await context.UserRoles
            .AsNoTracking()
            .Join(context.Roles, userRole => userRole.RoleId, role => role.Id,
                (userRole, role) => new { userRole.UserId, role.NormalizedName })
            .Where(item => item.NormalizedName == normalized)
            .Select(item => item.UserId)
            .OrderBy(id => id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<AccessUser?> FindUserAsync(string userId, CancellationToken cancellationToken)
    {
        var users = await LoadUsersAsync([userId], cancellationToken);
        return users.Count > 0 ? users[0] : null;
    }

    public async Task<PagedResponse<AccessUser>> ListUsersInRolesAsync(
        IReadOnlyCollection<string> roleNames, int page, int pageSize, CancellationToken cancellationToken)
    {
        var normalized = roleNames.Select(name => roleManager.NormalizeKey(name.Trim())).ToList();

        var query = userManager.Users
            .AsNoTracking()
            .Where(user => context.UserRoles.Any(userRole =>
                userRole.UserId == user.Id
                && context.Roles.Any(role => role.Id == userRole.RoleId && normalized.Contains(role.NormalizedName!))));

        var totalCount = await query.CountAsync(cancellationToken);

        var ids = await query
            .OrderBy(user => user.SearchName)
            .ThenBy(user => user.Email)
            .ThenBy(user => user.Id)
            .Skip(Paging.Offset(page, pageSize))
            .Take(pageSize)
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

        var users = await LoadUsersAsync(ids, cancellationToken);
        var ordered = ids.Select(id => users.First(user => user.Id == id)).ToList();
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResponse<AccessUser>(ordered, page, pageSize, totalCount, totalPages);
    }

    public async Task<IReadOnlyList<string>> ListPermissionCandidateIdsAsync(
        IReadOnlyCollection<string> grantingRoleNames, CancellationToken cancellationToken)
    {
        if (grantingRoleNames.Count == 0)
        {
            return [];
        }

        var normalized = grantingRoleNames.Select(name => roleManager.NormalizeKey(name.Trim())).ToList();
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var permanent = await context.UserRoles
            .AsNoTracking()
            .Where(userRole => context.Roles.Any(role =>
                role.Id == userRole.RoleId && normalized.Contains(role.NormalizedName!)))
            .Select(userRole => userRole.UserId)
            .ToListAsync(cancellationToken);

        var temporary = await context.AccessRequests
            .AsNoTracking()
            .Where(item => item.Status == AccessRequestStatus.Approved
                && item.GrantStartsAt <= now
                && item.GrantExpiresAt > now
                && context.Roles.Any(role =>
                    role.Id == item.RoleId && normalized.Contains(role.NormalizedName!)))
            .Select(item => item.RequesterId)
            .ToListAsync(cancellationToken);

        return permanent.Concat(temporary).Distinct(StringComparer.Ordinal).ToList();
    }
}
