using System.Collections.Frozen;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common.Access;

public sealed record AccessRole(string Name, bool IsSystem, IReadOnlySet<string> Permissions);

public sealed record AccessTemporaryGrant(string Role, DateTime ExpiresAt, Guid RequestId = default);

public sealed record AccessUser(
    string Id,
    string FullName,
    string Email,
    bool IsActive,
    IReadOnlySet<string> Roles,
    IReadOnlyList<AccessTemporaryGrant>? TemporaryGrants = null)
{
    public IReadOnlyList<AccessTemporaryGrant> Grants => TemporaryGrants ?? [];
}

public sealed class AccessSnapshot
{
    public AccessSnapshot(IEnumerable<AccessRole> roles, IEnumerable<AccessUser> users)
        : this(roles, users, Permissions.All)
    {
    }

    public AccessSnapshot(IEnumerable<AccessRole> roles, IEnumerable<AccessUser> users, IReadOnlyList<string> catalog)
    {
        Roles = roles
            .Select(role => role with { Permissions = role.Permissions.ToFrozenSet(StringComparer.Ordinal) })
            .ToFrozenDictionary(role => role.Name, StringComparer.OrdinalIgnoreCase);

        Users = users
            .Select(user => user with { Roles = user.Roles.ToFrozenSet(StringComparer.OrdinalIgnoreCase) })
            .ToFrozenDictionary(user => user.Id, StringComparer.Ordinal);

        Catalog = catalog.ToList().AsReadOnly();
    }

    public IReadOnlyDictionary<string, AccessRole> Roles { get; }

    public IReadOnlyDictionary<string, AccessUser> Users { get; }

    public IReadOnlyList<string> Catalog { get; }

    public AccessRole? FindRole(string? name)
    {
        return name is not null && Roles.TryGetValue(name.Trim(), out var role) ? role : null;
    }

    public AccessUser? FindUser(string? userId)
    {
        return userId is not null && Users.TryGetValue(userId, out var user) ? user : null;
    }

    public bool IsSensitive(string permission)
    {
        return Permissions.IsSensitive(permission);
    }

    public AccessSnapshot With(IEnumerable<AccessRole> roles, IEnumerable<AccessUser> users)
    {
        return new AccessSnapshot(roles, users, Catalog);
    }
}
