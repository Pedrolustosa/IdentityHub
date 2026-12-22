using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Tests;

internal static class TestApiKeys
{
    public static ApiKey Create(
        string name = "CI key",
        string userId = "user-1",
        string prefix = "ihk_abcd",
        string keyHash = "secret-hash",
        ApiKeyScope scope = ApiKeyScope.ReadOnly,
        DateTime? createdAt = null,
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        Guid? id = null)
    {
        var apiKey = ApiKey.Create(
            id ?? Guid.NewGuid(), userId, name, prefix, keyHash, scope, createdAt ?? DateTime.UtcNow, expiresAt);

        if (revokedAt is { } revoked)
        {
            apiKey.Revoke(revoked);
        }

        return apiKey;
    }
}
