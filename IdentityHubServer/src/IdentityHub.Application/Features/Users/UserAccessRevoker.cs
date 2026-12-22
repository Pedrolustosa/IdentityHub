using IdentityHub.Application.Abstractions;

namespace IdentityHub.Application.Features.Users;

public sealed record UserAccessRevocation(int Sessions, ApiKeyRevocation ApiKeys);

public class UserAccessRevoker(
    IRefreshTokenRepository refreshTokens,
    IApiKeyRevoker apiKeys,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IOidcSessionRevoker oidcSessions)
{
    public async Task<UserAccessRevocation> RevokeAsync(
        string userId, ApiKeyRevocationReason reason, CancellationToken cancellationToken)
    {
        var active = await refreshTokens.GetActiveByUserAsync(userId, cancellationToken);

        await refreshTokens.RevokeAllForUserAsync(userId, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);
        var revocation = await apiKeys.RevokeForUserAsync(userId, reason, cancellationToken);
        await versions.IncrementForUserAsync(userId, cancellationToken);

        return new UserAccessRevocation(active.Count, revocation);
    }

    public async Task CompleteAsync(string userId, UserAccessRevocation revocation, CancellationToken cancellationToken)
    {
        apiKeys.Completed(revocation.ApiKeys);
        sessions.InvalidateUser(userId);
        await oidcSessions.RevokeUserAsync(userId, cancellationToken);
    }
}
