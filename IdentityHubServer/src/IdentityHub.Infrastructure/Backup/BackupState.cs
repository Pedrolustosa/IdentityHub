namespace IdentityHub.Infrastructure.Backup;

public sealed class BackupState
{
    private readonly Lock gate = new();
    private DateTime? lastSuccess;
    private DateTime? lastFailure;

    public DateTime? LastSuccessAtUtc
    {
        get
        {
            lock (gate)
            {
                return lastSuccess;
            }
        }
    }

    public DateTime? LastFailureAtUtc
    {
        get
        {
            lock (gate)
            {
                return lastFailure;
            }
        }
    }

    public void RecordSuccess(DateTime at)
    {
        lock (gate)
        {
            lastSuccess = at;
        }
    }

    public void RecordFailure(DateTime at)
    {
        lock (gate)
        {
            lastFailure = at;
        }
    }
}
