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

    public Guid Id { get; set; }
    public string RequesterId { get; set; } = string.Empty;
    public string RequesterEmail { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public int RequestedHours { get; set; }
    public string Reason { get; set; } = string.Empty;
    public AccessRequestStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DeciderId { get; set; }
    public string? DeciderEmail { get; set; }
    public string? DecisionNote { get; set; }
    public int? GrantedHours { get; set; }
    public DateTime? GrantStartsAt { get; set; }
    public DateTime? GrantExpiresAt { get; set; }
    public DateTime? EndedAt { get; set; }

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

    public void Approve(string deciderId, string? deciderEmail, string? note, int grantedHours, DateTime now)
    {
        Status = AccessRequestStatus.Approved;
        DecidedAt = now;
        DeciderId = deciderId;
        DeciderEmail = deciderEmail;
        DecisionNote = note;
        GrantedHours = grantedHours;
        GrantStartsAt = now;
        GrantExpiresAt = now.AddHours(grantedHours);
    }

    public void Deny(string deciderId, string? deciderEmail, string note, DateTime now)
    {
        Status = AccessRequestStatus.Denied;
        DecidedAt = now;
        DeciderId = deciderId;
        DeciderEmail = deciderEmail;
        DecisionNote = note;
    }

    public void Cancel(DateTime now)
    {
        Status = AccessRequestStatus.Cancelled;
        EndedAt = now;
    }

    public void Revoke(string? note, DateTime now)
    {
        Status = AccessRequestStatus.Revoked;
        EndedAt = now;

        if (note is not null)
        {
            DecisionNote = note;
        }
    }
}
