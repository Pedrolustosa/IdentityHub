using IdentityHub.Application.Abstractions;

namespace IdentityHub.Tests;

internal sealed class SessionFakes(Action<string>? record = null)
    : ISessionInvalidator, ITokenVersionService, IOidcSessionRevoker, IApiKeyRevoker
{
    public IReadOnlyList<string> RoleMembers { get; init; } = [];

    public int ApiKeys { get; init; }

    public void InvalidateSession(Guid sessionId) => record?.Invoke($"invalidate session {sessionId}");

    public void InvalidateUser(string userId) => record?.Invoke($"invalidate {userId}");

    public void InvalidateAll() => record?.Invoke("invalidate all");

    public Task IncrementForAllAsync(CancellationToken cancellationToken)
    {
        record?.Invoke("increment all");

        return Task.CompletedTask;
    }

    public Task IncrementForUserAsync(string userId, CancellationToken cancellationToken)
    {
        record?.Invoke($"increment {userId}");

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> IncrementForRoleAsync(string roleId, CancellationToken cancellationToken)
    {
        record?.Invoke($"increment role {roleId}");

        return Task.FromResult(RoleMembers);
    }

    public Task RevokeUserAsync(string userId, CancellationToken cancellationToken)
    {
        record?.Invoke($"revoke oidc {userId}");

        return Task.CompletedTask;
    }

    public Task RevokeAllUsersAsync(CancellationToken cancellationToken)
    {
        record?.Invoke("revoke oidc all");

        return Task.CompletedTask;
    }

    public Task<ApiKeyRevocation> RevokeForUserAsync(
        string userId, ApiKeyRevocationReason reason, CancellationToken cancellationToken) =>
        Task.FromResult(new ApiKeyRevocation(userId, reason, ApiKeys));

    public Task<ApiKeyRevocation> RevokeAllAsync(ApiKeyRevocationReason reason, CancellationToken cancellationToken) =>
        Task.FromResult(new ApiKeyRevocation(null, reason, ApiKeys));

    public void Completed(ApiKeyRevocation revocation)
    {
    }
}
