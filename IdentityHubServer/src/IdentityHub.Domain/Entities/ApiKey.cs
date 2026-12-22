using System.Linq.Expressions;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Domain.Entities;

public class ApiKey
{
    public static readonly TimeSpan UsageRecordInterval = TimeSpan.FromMinutes(1);
    public const int MinNameLength = 3;
    public const int MaxNameLength = 80;
    public const int MaxLifetimeDays = 365;
    public const int MaxIpLength = 64;

    private static readonly Expression<Func<ApiKey, DateTime, bool>> ActiveRule =
        (key, now) => key.RevokedAt == null && (key.ExpiresAt == null || key.ExpiresAt > now);

    private static readonly Func<ApiKey, DateTime, bool> IsActiveAt = ActiveRule.Compile();

    private ApiKey()
    {
    }

    public Guid Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Prefix { get; private set; } = string.Empty;
    public string KeyHash { get; private set; } = string.Empty;
    public ApiKeyScope Scope { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ExpiresAt { get; private set; }
    public DateTime? LastUsedAt { get; private set; }
    public string? LastUsedIp { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public static ApiKey Create(
        Guid id,
        string userId,
        string name,
        string prefix,
        string keyHash,
        ApiKeyScope scope,
        DateTime createdAt,
        DateTime? expiresAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id is required.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyHash);

        if (name.Length is < MinNameLength or > MaxNameLength || name != name.Trim())
        {
            throw new ArgumentOutOfRangeException(nameof(name));
        }

        if (!Enum.IsDefined(scope))
        {
            throw new ArgumentOutOfRangeException(nameof(scope));
        }

        if (expiresAt is { } expires && (expires <= createdAt || expires > createdAt.AddDays(MaxLifetimeDays)))
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt));
        }

        return new ApiKey
        {
            Id = id,
            UserId = userId,
            Name = name,
            Prefix = prefix,
            KeyHash = keyHash,
            Scope = scope,
            CreatedAt = createdAt,
            ExpiresAt = expiresAt
        };
    }

    public static Expression<Func<ApiKey, bool>> ActiveAt(DateTime now)
    {
        var moment = new Moment(now);
        var body = new Rebind(ActiveRule.Parameters[1], Expression.Property(Expression.Constant(moment), nameof(Moment.Value)))
            .Visit(ActiveRule.Body);

        return Expression.Lambda<Func<ApiKey, bool>>(body, ActiveRule.Parameters[0]);
    }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTime now) => ExpiresAt is not null && ExpiresAt <= now;

    public bool IsActive(DateTime now) => IsActiveAt(this, now);

    public ApiKeyStatus GetStatus(DateTime now) =>
        IsRevoked ? ApiKeyStatus.Revoked : IsExpired(now) ? ApiKeyStatus.Expired : ApiKeyStatus.Active;

    public bool Revoke(DateTime now)
    {
        if (IsRevoked)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }

    public bool TryRecordUsage(DateTime now, string? ipAddress)
    {
        if (LastUsedAt is not null && now - LastUsedAt.Value < UsageRecordInterval)
        {
            return false;
        }

        LastUsedAt = now;
        LastUsedIp = ipAddress is { Length: > MaxIpLength } ? ipAddress[..MaxIpLength] : ipAddress;
        return true;
    }

    private sealed record Moment(DateTime Value);

    private sealed class Rebind(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
