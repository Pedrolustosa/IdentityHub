namespace IdentityHub.Domain.Entities;

public class RefreshToken
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public Guid SessionId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public string? UserAgent { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
    public DateTime? ReplacedAt { get; set; }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && utcNow < ExpiresAt;

    public bool WasRotated => ReplacedByTokenId is not null;

    public void MarkReplaced(Guid successorId, DateTime utcNow)
    {
        RevokedAt = utcNow;
        ReplacedByTokenId = successorId;
        ReplacedAt = utcNow;
    }

    public void Revoke(DateTime utcNow)
    {
        RevokedAt = utcNow;
    }
}
