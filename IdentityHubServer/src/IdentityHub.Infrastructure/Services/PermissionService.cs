using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace IdentityHub.Infrastructure.Services;

public class PermissionService(AppDbContext context, IMemoryCache cache, TimeProvider timeProvider) : IPermissionService
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan UserCacheDuration = TimeSpan.FromSeconds(60);

    private const string VersionKey = "permissions:version";
    private const string UserVersionPrefix = "permissions:user-version:";

    private static readonly object VersionLock = new();

    private static readonly string AdminNormalized = Roles.Admin.ToUpperInvariant();

    public async Task<IReadOnlyList<string>> GetPermissionsAsync(
        IEnumerable<string> roleNames, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(roleNames);

        if (normalized.Contains(AdminNormalized))
        {
            return Permissions.All;
        }

        if (normalized.Count == 0)
        {
            return [];
        }

        var key = $"permissions:v{GetVersion()}:{string.Join('|', normalized)}";

        var permissions = await cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheDuration;

            var granted = await context.RolePermissions
                .AsNoTracking()
                .Join(context.Roles, permission => permission.RoleId, role => role.Id,
                    (permission, role) => new { permission.Permission, role.NormalizedName })
                .Where(item => item.NormalizedName != null && normalized.Contains(item.NormalizedName))
                .Select(item => item.Permission)
                .Distinct()
                .ToListAsync(cancellationToken);

            IReadOnlyList<string> ordered = Permissions.All.Where(granted.Contains).ToList();
            return ordered;
        });

        return permissions ?? [];
    }

    public async Task<bool> HasPermissionAsync(
        IEnumerable<string> roleNames, string permission, CancellationToken cancellationToken = default)
    {
        var permissions = await GetPermissionsAsync(roleNames, cancellationToken);
        return permissions.Contains(permission);
    }

    public async Task<PermissionsResponse> GetUserPermissionsAsync(
        string userId, IEnumerable<string> roleNames, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(roleNames);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return new PermissionsResponse(
                normalized.Contains(AdminNormalized), await GetPermissionsAsync(normalized, cancellationToken), []);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var key = $"permissions:v{GetVersion()}:u{GetUserVersion(userId)}:{userId}:{string.Join('|', normalized)}";

        if (cache.TryGetValue(key, out UserPermissionsEntry? cached) && cached is not null && now < cached.ValidUntil)
        {
            return cached.Response;
        }

        var built = await BuildAsync(userId, normalized, now, cancellationToken);

        cache.Set(key, built, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = UserCacheDuration });

        return built.Response;
    }

    public async Task<bool> HasUserPermissionAsync(
        string userId, IEnumerable<string> roleNames, string permission, CancellationToken cancellationToken = default)
    {
        var response = await GetUserPermissionsAsync(userId, roleNames, cancellationToken);
        return response.Permissions.Contains(permission);
    }

    public void Invalidate()
    {
        lock (VersionLock)
        {
            cache.Set(VersionKey, GetVersion() + 1);
        }
    }

    public void InvalidateUser(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        lock (VersionLock)
        {
            cache.Set(UserVersionPrefix + userId, GetUserVersion(userId) + 1);
        }
    }

    private async Task<UserPermissionsEntry> BuildAsync(
        string userId, IReadOnlyList<string> normalized, DateTime now, CancellationToken cancellationToken)
    {
        var permanent = await GetPermissionsAsync(normalized, cancellationToken);

        var grants = await context.AccessRequests
            .AsNoTracking()
            .Where(item => item.RequesterId == userId
                && item.Status == AccessRequestStatus.Approved
                && item.GrantStartsAt <= now
                && item.GrantExpiresAt > now)
            .Select(item => new { item.RoleId, item.RoleName, ExpiresAt = item.GrantExpiresAt!.Value })
            .ToListAsync(cancellationToken);

        var roleIds = grants.Select(grant => grant.RoleId).Distinct().ToList();

        List<(string Id, string? Name, string? NormalizedName)> roles = [];
        List<string> temporary = [];

        if (roleIds.Count > 0)
        {
            var found = await context.Roles
                .AsNoTracking()
                .Where(role => roleIds.Contains(role.Id))
                .Select(role => new { role.Id, role.Name, role.NormalizedName })
                .ToListAsync(cancellationToken);

            roles = found.Select(role => (role.Id, role.Name, role.NormalizedName)).ToList();

            temporary = await context.RolePermissions
                .AsNoTracking()
                .Where(item => roleIds.Contains(item.RoleId))
                .Select(item => item.Permission)
                .Distinct()
                .ToListAsync(cancellationToken);
        }

        var temporaryAdmin = roles.Any(role => role.NormalizedName == AdminNormalized);
        var isAdmin = normalized.Contains(AdminNormalized) || temporaryAdmin;

        IReadOnlyList<string> effective = isAdmin
            ? Permissions.All
            : Permissions.All.Where(permission => permanent.Contains(permission) || temporary.Contains(permission)).ToList();

        IReadOnlyList<TemporaryGrantDto> temporaryGrants = grants
            .OrderBy(grant => grant.ExpiresAt)
            .Select(grant => new TemporaryGrantDto(
                roles.Where(role => role.Id == grant.RoleId).Select(role => role.Name).FirstOrDefault() ?? grant.RoleName,
                DateTime.SpecifyKind(grant.ExpiresAt, DateTimeKind.Utc)))
            .ToList();

        var validUntil = now + UserCacheDuration;

        if (grants.Count > 0)
        {
            var earliest = grants.Min(grant => grant.ExpiresAt);
            validUntil = earliest < validUntil ? earliest : validUntil;
        }

        return new UserPermissionsEntry(new PermissionsResponse(isAdmin, effective, temporaryGrants), validUntil);
    }

    private static List<string> Normalize(IEnumerable<string> roleNames)
    {
        return roleNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private long GetVersion()
    {
        return cache.TryGetValue(VersionKey, out long version) ? version : 0;
    }

    private long GetUserVersion(string userId)
    {
        return cache.TryGetValue(UserVersionPrefix + userId, out long version) ? version : 0;
    }

    private sealed record UserPermissionsEntry(PermissionsResponse Response, DateTime ValidUntil);
}
