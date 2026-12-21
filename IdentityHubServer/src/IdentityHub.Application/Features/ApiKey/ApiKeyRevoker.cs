using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Application.Features.ApiKey;

public class ApiKeyRevoker(IApiKeyRepository apiKeys, ISecurityMetrics metrics, TimeProvider timeProvider) : IApiKeyRevoker
{
    public async Task<ApiKeyRevocation> RevokeForUserAsync(
        string userId, ApiKeyRevocationReason reason, CancellationToken cancellationToken)
    {
        var count = await apiKeys.RevokeAllByUserAsync(userId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        return new ApiKeyRevocation(userId, reason, count);
    }

    public async Task<ApiKeyRevocation> RevokeAllAsync(ApiKeyRevocationReason reason, CancellationToken cancellationToken)
    {
        var count = await apiKeys.RevokeAllAsync(timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

        return new ApiKeyRevocation(null, reason, count);
    }

    public void Completed(ApiKeyRevocation revocation)
    {
        if (revocation.Count > 0)
        {
            metrics.ApiKeysRevoked(revocation.Reason, revocation.Count);
        }
    }
}
