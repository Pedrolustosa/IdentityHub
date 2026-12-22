namespace IdentityHub.Infrastructure.Security;

public sealed class LoginThrottleMaintenance
{
    public const int PruneBatchSize = 200;

    public static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(1);

    private long nextPrune = long.MinValue;
    private long nextCapacityWarning = long.MinValue;

    public bool TryStartPrune(DateTime now) => TryClaim(ref nextPrune, now, PruneInterval);

    public bool TryClaimCapacityWarning(DateTime now, TimeSpan window) => TryClaim(ref nextCapacityWarning, now, window);

    private static bool TryClaim(ref long next, DateTime now, TimeSpan interval)
    {
        var current = Interlocked.Read(ref next);

        return now.Ticks >= current
            && Interlocked.CompareExchange(ref next, (now + interval).Ticks, current) == current;
    }
}
