using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Sessions;

public sealed class SessionStateCache(
    IMemoryCache cache, IOptions<SessionValidationSettings> options, IOptions<JwtSettings> jwt) : ISessionInvalidator
{
    private readonly TimeSpan activeLifetime = TimeSpan.FromSeconds(options.Value.CacheSeconds);
    private readonly TimeSpan revokedLifetime = TimeSpan.FromMinutes(jwt.Value.AccessTokenMinutes);
    private long lastEpoch;
    private long globalEpoch;

    private bool IsEnabled => activeLifetime > TimeSpan.Zero;

    public object CreateKey(string userId, Guid sessionId)
    {
        return new StateKey(
            userId,
            sessionId,
            Interlocked.Read(ref globalEpoch),
            ReadEpoch(new UserEpochKey(userId)),
            ReadEpoch(new SessionEpochKey(sessionId)));
    }

    public SessionState? Find(object key)
    {
        return IsEnabled && cache.TryGetValue(key, out SessionState? state) ? state : null;
    }

    public void Store(object key, SessionState state)
    {
        if (IsEnabled)
        {
            cache.Set(key, state, state is { IsActive: true, HasActiveSession: true } ? activeLifetime : revokedLifetime);
        }
    }

    public void InvalidateSession(Guid sessionId)
    {
        RenewEpoch(new SessionEpochKey(sessionId));
    }

    public void InvalidateUser(string userId)
    {
        RenewEpoch(new UserEpochKey(userId));
    }

    public void InvalidateAll()
    {
        Interlocked.Increment(ref globalEpoch);
    }

    private long ReadEpoch(object key)
    {
        return cache.TryGetValue(key, out long epoch) ? epoch : 0;
    }

    private void RenewEpoch(object key)
    {
        cache.Set(key, Interlocked.Increment(ref lastEpoch), new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = 2 * (activeLifetime + revokedLifetime),
            Priority = CacheItemPriority.NeverRemove
        });
    }

    private sealed record StateKey(
        string UserId, Guid SessionId, long GlobalEpoch, long UserEpoch, long SessionEpoch);

    private sealed record UserEpochKey(string UserId);

    private sealed record SessionEpochKey(Guid SessionId);
}
