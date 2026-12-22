using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Entities;

public class AccessRequest
{
    public const int MinHours = 1;
    public const int MaxHours = 72;
    public const int ReasonMinLength = 10;
    public const int ReasonMaxLength = 500;
    public const int NoteMinLength = 3;
    public const int NoteMaxLength = 500;

    private AccessRequest()
    {
    }

    public Guid Id { get; private set; }
    public string RequesterId { get; private set; } = string.Empty;
    public string RequesterEmail { get; private set; } = string.Empty;
    public string RoleId { get; private set; } = string.Empty;
    public string RoleName { get; private set; } = string.Empty;
    public int RequestedHours { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public AccessRequestStatus Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public string? DeciderId { get; private set; }
    public string? DeciderEmail { get; private set; }
    public string? DecisionNote { get; private set; }
    public int? GrantedHours { get; private set; }
    public DateTime? GrantStartsAt { get; private set; }
    public DateTime? GrantExpiresAt { get; private set; }
    public DateTime? EndedAt { get; private set; }

    public static AccessRequest Create(
        Guid id,
        string requesterId,
        string requesterEmail,
        string roleId,
        string roleName,
        int requestedHours,
        string reason,
        DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requesterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        ArgumentNullException.ThrowIfNull(requesterEmail);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentOutOfRangeException.ThrowIfLessThan(requestedHours, MinHours);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(requestedHours, MaxHours);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id is required.", nameof(id));
        }

        if (reason.Length is < ReasonMinLength or > ReasonMaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        return new AccessRequest
        {
            Id = id,
            RequesterId = requesterId,
            RequesterEmail = requesterEmail,
            RoleId = roleId,
            RoleName = roleName,
            RequestedHours = requestedHours,
            Reason = reason,
            Status = AccessRequestStatus.Pending,
            CreatedAt = now
        };
    }

    public bool IsActive(DateTime now) =>
        Status == AccessRequestStatus.Approved
        && GrantStartsAt is not null
        && GrantExpiresAt is not null
        && GrantStartsAt.Value <= now
        && now < GrantExpiresAt.Value;

    public bool IsPendingExpired(DateTime now, int pendingHours) =>
        Status == AccessRequestStatus.Pending && CreatedAt.AddHours(pendingHours) <= now;

    public bool IsOpenPending(DateTime now, int pendingHours) =>
        Status == AccessRequestStatus.Pending && !IsPendingExpired(now, pendingHours);

    public AccessRequestStatus GetEffectiveStatus(DateTime now, int pendingHours)
    {
        if (IsPendingExpired(now, pendingHours))
        {
            return AccessRequestStatus.Expired;
        }

        if (Status == AccessRequestStatus.Approved && GrantExpiresAt is not null && GrantExpiresAt.Value <= now)
        {
            return AccessRequestStatus.Expired;
        }

        return Status;
    }

    public long? GetRemainingSeconds(DateTime now) =>
        IsActive(now) ? (long)Math.Ceiling((GrantExpiresAt!.Value - now).TotalSeconds) : null;

    public bool Approve(string deciderId, string? deciderEmail, string? note, int grantedHours, DateTime now)
    {
        if (Status != AccessRequestStatus.Pending)
        {
            return false;
        }

        Status = AccessRequestStatus.Approved;
        DecidedAt = now;
        DeciderId = deciderId;
        DeciderEmail = deciderEmail;
        DecisionNote = note;
        GrantedHours = grantedHours;
        GrantStartsAt = now;
        GrantExpiresAt = now.AddHours(grantedHours);
        return true;
    }

    public bool Deny(string deciderId, string? deciderEmail, string note, DateTime now)
    {
        if (Status != AccessRequestStatus.Pending)
        {
            return false;
        }

        Status = AccessRequestStatus.Denied;
        DecidedAt = now;
        DeciderId = deciderId;
        DeciderEmail = deciderEmail;
        DecisionNote = note;
        return true;
    }

    public bool Cancel(DateTime now)
    {
        if (Status != AccessRequestStatus.Pending)
        {
            return false;
        }

        Status = AccessRequestStatus.Cancelled;
        EndedAt = now;
        return true;
    }

    public bool Revoke(string? note, DateTime now)
    {
        if (!IsActive(now))
        {
            return false;
        }

        Status = AccessRequestStatus.Revoked;
        EndedAt = now;

        if (note is not null)
        {
            DecisionNote = note;
        }

        return true;
    }
}
