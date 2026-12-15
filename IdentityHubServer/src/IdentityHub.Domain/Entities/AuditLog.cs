using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Entities;

public class AuditLog
{
    public Guid Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public AuditAction Action { get; set; }
    public string? ActorUserId { get; set; }
    public string? ActorEmail { get; set; }
    public string? TargetUserId { get; set; }
    public string? TargetEmail { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? Details { get; set; }
    public bool Succeeded { get; set; }
    public long? Sequence { get; set; }
    public string? PreviousHash { get; set; }
    public string? Hash { get; set; }
    public string? HashKeyId { get; set; }
    public int HashVersion { get; set; }
}
