namespace IdentityHub.Infrastructure.Cleanup;

public sealed class TokenCleanupState
{
    private readonly object gate = new();
    private DateTime? startedAtUtc;
    private DateTime? lastSuccessAtUtc;
    private DateTime? lastFailureAtUtc;

    public DateTime? StartedAtUtc
    {
        get
        {
            lock (gate)
            {
                return startedAtUtc;
            }
        }
    }

    public DateTime? LastSuccessAtUtc
    {
        get
        {
            lock (gate)
            {
                return lastSuccessAtUtc;
            }
        }
    }

    public DateTime? LastFailureAtUtc
    {
        get
        {
            lock (gate)
            {
                return lastFailureAtUtc;
            }
        }
    }

    public void MarkStarted(DateTime utcNow)
    {
        lock (gate)
        {
            startedAtUtc ??= utcNow;
        }
    }

    public void RecordSuccess(DateTime utcNow)
    {
        lock (gate)
        {
            lastSuccessAtUtc = utcNow;
        }
    }

    public void RecordFailure(DateTime utcNow)
    {
        lock (gate)
        {
            lastFailureAtUtc = utcNow;
        }
    }
}
