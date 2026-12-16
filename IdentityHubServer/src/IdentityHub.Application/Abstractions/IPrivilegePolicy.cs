using IdentityHub.Application.Common;

namespace IdentityHub.Application.Abstractions;

public enum PrivilegePossession
{
    PermanentRoles,
    Effective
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
}
