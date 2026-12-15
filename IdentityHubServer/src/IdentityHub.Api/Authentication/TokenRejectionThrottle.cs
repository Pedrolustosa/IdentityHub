using Microsoft.Extensions.Caching.Memory;

namespace IdentityHub.Api.Authentication;

public sealed class TokenRejectionThrottle(IMemoryCache cache)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private readonly Lock gate = new();

    public bool TryEnter(string session)
    {
        var key = new ThrottleKey(session);

        lock (gate)
        {
            if (cache.TryGetValue(key, out _))
            {
                return false;
            }

            cache.Set(key, true, Window);

            return true;
        }
    }

    private sealed record ThrottleKey(string Session);
}
