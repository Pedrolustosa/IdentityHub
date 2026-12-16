namespace IdentityHub.Tests;

public sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset utcNow;

    public FakeTimeProvider(DateTimeOffset? utcNow = null)
    {
        this.utcNow = utcNow ?? DateTimeOffset.UtcNow;
    }

    public override DateTimeOffset GetUtcNow() => utcNow;

    public void Advance(TimeSpan delta) => utcNow += delta;

    public void SetUtcNow(DateTimeOffset value) => utcNow = value;
}
