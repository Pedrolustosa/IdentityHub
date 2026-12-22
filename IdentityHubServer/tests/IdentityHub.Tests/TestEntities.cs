using System.Linq.Expressions;
using System.Reflection;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Security;

namespace IdentityHub.Tests;

internal static class TestEntities
{
    public static RefreshToken RefreshToken(
        Guid? id = null,
        string userId = "user-1",
        Guid? sessionId = null,
        string? tokenHash = null,
        string? userAgent = null,
        string? ipAddress = null,
        DateTime createdAt = default,
        DateTime lastUsedAt = default,
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        Guid? replacedByTokenId = null,
        DateTime? replacedAt = null)
    {
        var token = Domain.Entities.RefreshToken.Issue(
            id ?? Guid.NewGuid(),
            userId,
            tokenHash ?? RefreshTokenHasher.Hash(Guid.NewGuid().ToString()),
            createdAt,
            createdAt.AddDays(1));
        token.AttachSession(sessionId ?? Guid.Empty, createdAt, lastUsedAt, userAgent, ipAddress);

        return token
            .Set(item => item.ExpiresAt, expiresAt ?? DateTime.UtcNow.AddDays(1))
            .Set(item => item.RevokedAt, revokedAt)
            .Set(item => item.ReplacedByTokenId, replacedByTokenId)
            .Set(item => item.ReplacedAt, replacedAt);
    }

    public static T Set<T, TValue>(this T entity, Expression<Func<T, TValue>> property, TValue value)
    {
        var member = (PropertyInfo)((MemberExpression)property.Body).Member;
        member.SetValue(entity, value);
        return entity;
    }
}
