using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace IdentityHub.Infrastructure.Services;

public class PermissionService(AppDbContext context, IMemoryCache cache) : IPermissionService
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    private const string VersionKey = "permissions:version";

    private static readonly object VersionLock = new();

    private static readonly string AdminNormalized = Roles.Admin.ToUpperInvariant();

    public async Task<IReadOnlyList<string>> GetPermissionsAsync(
        IEnumerable<string> roleNames, CancellationToken cancellationToken = default)
    {
        var normalized = roleNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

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

    public void Invalidate()
    {
        lock (VersionLock)
        {
            cache.Set(VersionKey, GetVersion() + 1);
        }
    }

    private long GetVersion()
    {
        return cache.TryGetValue(VersionKey, out long version) ? version : 0;
    }
}
