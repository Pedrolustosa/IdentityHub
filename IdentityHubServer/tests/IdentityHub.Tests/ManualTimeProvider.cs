namespace IdentityHub.Tests;

public sealed class ManualTimeProvider(DateTime start) : TimeProvider
{
    private DateTimeOffset now = new(DateTime.SpecifyKind(start, DateTimeKind.Utc));

    public DateTime UtcNow => now.UtcDateTime;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan delta)
    {
        now = now.Add(delta);
    }

    public void Set(DateTime value)
    {
        now = new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc));
    }
}
