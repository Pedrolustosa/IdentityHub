using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Entities;

public class ApiKey
{
    public static readonly TimeSpan UsageRecordInterval = TimeSpan.FromMinutes(1);

    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Prefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public ApiKeyScope Scope { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public string? LastUsedIp { get; set; }
    public DateTime? RevokedAt { get; set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTime now) => ExpiresAt is not null && ExpiresAt <= now;

    public bool IsActive(DateTime now) => !IsRevoked && !IsExpired(now);

    public ApiKeyStatus GetStatus(DateTime now) =>
        IsRevoked ? ApiKeyStatus.Revoked : IsExpired(now) ? ApiKeyStatus.Expired : ApiKeyStatus.Active;

    public void Revoke(DateTime now)
    {
        RevokedAt ??= now;
    }

    public bool TryRecordUsage(DateTime now, string? ipAddress)
    {
        if (LastUsedAt is not null && now - LastUsedAt.Value < UsageRecordInterval)
        {
            return false;
        }

        LastUsedAt = now;
        LastUsedIp = ipAddress is { Length: > 64 } ? ipAddress[..64] : ipAddress;
        return true;
    }
}
