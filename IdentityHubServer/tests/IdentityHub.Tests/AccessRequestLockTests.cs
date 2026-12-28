using IdentityHub.Infrastructure.Services;

namespace IdentityHub.Tests;

public sealed class AccessRequestLockTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly AccessRequestLock requesterLock = new();

    private Task<IDisposable> AcquireAsync(string requesterId, CancellationToken cancellationToken = default) =>
        requesterLock.AcquireAsync(requesterId, cancellationToken);

    [Fact]
    public async Task SameRequester_WaitsForTheHolder()
    {
        var held = await AcquireAsync("one");
        var waiting = AcquireAsync("one");

        Assert.False(waiting.IsCompleted);

        held.Dispose();
        (await waiting.WaitAsync(Limit)).Dispose();
        Assert.Equal(0, requesterLock.Count);
    }

    [Fact]
    public async Task OtherRequester_DoesNotWait()
    {
        using var held = await AcquireAsync("one");
        using var other = await AcquireAsync("two").WaitAsync(Limit);

        Assert.Equal(2, requesterLock.Count);
    }

    [Fact]
    public async Task DisposingTwice_ReleasesOnce()
    {
        var first = await AcquireAsync("one");
        var second = AcquireAsync("one");
        var third = AcquireAsync("one");

        first.Dispose();
        first.Dispose();
        var held = await second.WaitAsync(Limit);

        Assert.False(third.IsCompleted);
        held.Dispose();
        (await third.WaitAsync(Limit)).Dispose();
        Assert.Equal(0, requesterLock.Count);
    }

    [Fact]
    public async Task CancelledWait_LeavesNoEntryBehind()
    {
        using var cancellation = new CancellationTokenSource();
        var held = await AcquireAsync("one");
        var waiting = AcquireAsync("one", cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(1, requesterLock.Count);
        held.Dispose();
        Assert.Equal(0, requesterLock.Count);
    }

    [Fact]
    public async Task ManyRequesters_NeverOverlapAndLeaveNoEntries()
    {
        var inside = new int[4];

        await Task.WhenAll(Enumerable.Range(0, 200).Select(index => Task.Run(async () =>
        {
            var requester = index % inside.Length;

            using (await AcquireAsync($"user-{requester}"))
            {
                Assert.Equal(1, Interlocked.Increment(ref inside[requester]));
                await Task.Yield();
                Interlocked.Decrement(ref inside[requester]);
            }
        }))).WaitAsync(Limit);

        Assert.Equal(0, requesterLock.Count);
    }
}
