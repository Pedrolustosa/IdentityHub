using IdentityHub.Application.Abstractions;

namespace IdentityHub.Infrastructure.Services;

public sealed class AccessRequestLock : IAccessRequestLock
{
    private readonly Dictionary<string, Slot> slots = new(StringComparer.Ordinal);

    public int Count
    {
        get
        {
            lock (slots)
            {
                return slots.Count;
            }
        }
    }

    public async Task<IDisposable> AcquireAsync(string requesterId, CancellationToken cancellationToken)
    {
        var slot = Join(requesterId);

        try
        {
            await slot.Semaphore.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            Leave(requesterId, slot);

            throw;
        }

        return new Releaser(this, requesterId, slot);
    }

    private Slot Join(string requesterId)
    {
        lock (slots)
        {
            if (!slots.TryGetValue(requesterId, out var slot))
            {
                slot = new Slot();
                slots.Add(requesterId, slot);
            }

            slot.Users++;

            return slot;
        }
    }

    private void Leave(string requesterId, Slot slot)
    {
        lock (slots)
        {
            if (--slot.Users > 0)
            {
                return;
            }

            slots.Remove(requesterId);
        }

        slot.Semaphore.Dispose();
    }

    private sealed class Slot
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int Users { get; set; }
    }

    private sealed class Releaser(AccessRequestLock owner, string requesterId, Slot slot) : IDisposable
    {
        private Slot? held = slot;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref held, null) is not { } owned)
            {
                return;
            }

            owned.Semaphore.Release();
            owner.Leave(requesterId, owned);
        }
    }
}
