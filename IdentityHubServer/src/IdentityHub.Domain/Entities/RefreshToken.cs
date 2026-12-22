namespace IdentityHub.Domain.Entities;

public class RefreshToken
{
    private RefreshToken()
    {
    }

    public Guid Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public Guid SessionId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public string? UserAgent { get; private set; }
    public string? IpAddress { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime LastUsedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }
    public DateTime? ReplacedAt { get; private set; }

    public static RefreshToken Issue(Guid id, string userId, string tokenHash, DateTime createdAt, DateTime expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id is required.", nameof(id));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        return new RefreshToken
        {
            Id = id,
            UserId = userId,
            TokenHash = tokenHash,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt
        };
    }

    public void AttachSession(
        Guid sessionId, DateTime sessionCreatedAt, DateTime usedAt, string? userAgent, string? ipAddress)
    {
        SessionId = sessionId;
        CreatedAt = sessionCreatedAt;
        LastUsedAt = usedAt;
        UserAgent = userAgent;
        IpAddress = ipAddress;
    }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && utcNow < ExpiresAt;

    public bool WasRotated => ReplacedByTokenId is not null;

    public bool MarkReplaced(Guid successorId, DateTime utcNow)
    {
        if (!IsActive(utcNow))
        {
            return false;
        }

        RevokedAt = utcNow;
        ReplacedByTokenId = successorId;
        ReplacedAt = utcNow;
        return true;
    }

    public bool Revoke(DateTime utcNow)
    {
        if (RevokedAt is not null)
        {
            return false;
        }

        RevokedAt = utcNow;
        return true;
    }
}
