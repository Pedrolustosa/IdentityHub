using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Audit;

public sealed class AuditChainLock(IOptions<AuditSettings> options) : IDisposable
{
    private readonly SemaphoreSlim semaphore = new(1, 1);

    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        if (!await semaphore.WaitAsync(TimeSpan.FromSeconds(options.Value.ChainLockTimeoutSeconds), cancellationToken))
        {
            throw new TimeoutException("The audit chain lock could not be acquired in time.");
        }

        return new Releaser(semaphore);
    }

    public void Dispose() => semaphore.Dispose();

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private SemaphoreSlim? owned = semaphore;

        public void Dispose() => Interlocked.Exchange(ref owned, null)?.Release();
    }
}
