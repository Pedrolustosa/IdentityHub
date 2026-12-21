using IdentityHub.Application.Common;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Application.Abstractions;

public enum PrivilegePossession
{
    PermanentRoles,
    Effective
}

public sealed record PrivilegeActor(
    string UserId, IReadOnlyCollection<string> Roles, string? IpAddress, string? UserAgent);

public static class RoleOperations
{
    public const string Create = "role.create";
    public const string Rename = "role.rename";
    public const string SetPermissions = "role.set_permissions";
    public const string MakeRequestable = "role.make_requestable";
    public const string Delete = "role.delete";
}

public interface IPrivilegePolicy
{
    Task<bool> CanGrantAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        IEnumerable<string> permissions,
        PrivilegePossession possession,
        CancellationToken cancellationToken = default);

    Task<bool> CanModifyUserAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        string targetUserId,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureCanGrantPermanentlyAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        IEnumerable<string> permissions,
        string? targetUserId,
        string? ipAddress,
        string? userAgent,
        string? details,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureCanModifyUserAsync(
        string actorUserId,
        IEnumerable<string> actorRoles,
        string targetUserId,
        string? ipAddress,
        string? userAgent,
        string? details,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureOwnsAsync(
        PrivilegeActor actor,
        IEnumerable<string> permissions,
        PrivilegeOperation operation,
        string? targetUserId,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureCanManageUserAsync(
        PrivilegeActor actor,
        string targetUserId,
        PrivilegeOperation operation,
        CancellationToken cancellationToken = default);

    Task<Result> EnsureCanChangeRoleAsync(
        PrivilegeActor actor,
        IEnumerable<string> roleNames,
        string operation,
        CancellationToken cancellationToken = default);

    bool IsPublicRole(string? roleName);
}
