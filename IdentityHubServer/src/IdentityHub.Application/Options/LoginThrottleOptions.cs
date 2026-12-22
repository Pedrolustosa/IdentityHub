namespace IdentityHub.Application.Options;

public class LoginThrottleOptions
{
    public const string SectionName = "Auth:LoginThrottle";

    public static readonly IReadOnlyList<TimeSpan> DefaultLockDurations =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(30)
    ];

    public int MaxFailures { get; set; } = 5;

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(15);

    public List<TimeSpan>? LockDurations { get; set; }

    public TimeSpan ResetAfter { get; set; } = TimeSpan.FromHours(1);

    public const int MaxUnknownAccountAuditLimit = 1000;

    public const int MinEntries = 1000;

    public const int MaxEntriesLimit = 10_000_000;

    public int UnknownAccountAuditLimit { get; set; } = 5;

    public int MaxEntries { get; set; } = 20_000;

    public IReadOnlyList<TimeSpan> ResolvedLockDurations =>
        LockDurations is { Count: > 0 } configured ? configured : DefaultLockDurations;

    public TimeSpan LockDurationFor(int escalation)
    {
        var durations = ResolvedLockDurations;
        return durations[Math.Clamp(escalation, 0, durations.Count - 1)];
    }
}
