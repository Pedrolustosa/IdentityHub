using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static IdentityHub.Tests.AccessRequestTestContext;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Tests;

public sealed class AccessRequestIndexTests : IDisposable
{
    private readonly AccessRequestTestContext test = new();

    private IAccessRequestRepository Requests => test.Services.GetRequiredService<IAccessRequestRepository>();

    public void Dispose() => test.Dispose();

    private Entity Open(bool granted, string requester = Requester, string roleId = SupportRole) => granted
        ? Granted(requester, roleId, "Support", test.Clock.UtcNow, 2)
        : Pending(requester, roleId, "Support", test.Clock.UtcNow);

    private DateTime Cutoff => test.Clock.UtcNow.AddHours(-PendingHours);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SecondOpenRow_IsRefusedByTheDatabase(bool first, bool second)
    {
        test.AddRaw(Open(first));

        var exception = Assert.Throws<DbUpdateException>(() => test.AddRaw(Open(second)));

        Assert.True(UniqueViolation.Matches(exception));
    }

    [Fact]
    public void ClosedRowsAndOtherPairs_AreNotLimited()
    {
        var now = test.Clock.UtcNow;
        var cancelled = Open(false);
        var denied = Open(false);
        var revoked = Open(true);
        Assert.True(cancelled.Cancel(now));
        Assert.True(denied.Deny(Reviewer, null, "Not now", now));
        Assert.True(revoked.Revoke(null, now));

        test.AddRaw(cancelled);
        test.AddRaw(denied);
        test.AddRaw(revoked);
        test.AddRaw(Open(false));
        test.AddRaw(Open(false, roleId: BillingRole));
        test.AddRaw(Open(false, requester: WeakReviewer));

        Assert.Equal(6, test.Context.AccessRequests.Count());
    }

    [Fact]
    public async Task TryOpen_WhenTheRowAlreadyExists_ReturnsNotOpenedAndLeavesNothingPending()
    {
        test.AddRaw(Open(false));

        var opening = await Requests.TryOpenAsync(Open(false), test.Clock.UtcNow, Cutoff, CancellationToken.None);

        Assert.False(opening.Opened);
        Assert.Empty(opening.Expired);
        Assert.Empty(test.Context.ChangeTracker.Entries<Entity>());
        Assert.Equal(0, await test.Context.SaveChangesAsync());
        Assert.Equal(1, await test.Context.AccessRequests.CountAsync(item => item.Status == AccessRequestStatus.Pending));
    }

    [Fact]
    public async Task TryOpen_WithAnotherDatabaseFailure_DoesNotHideIt()
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(
            () => Requests.TryOpenAsync(Open(false, requester: "missing"), test.Clock.UtcNow, Cutoff, CancellationToken.None));

        Assert.False(UniqueViolation.Matches(exception));
        Assert.Equal(0, await test.Context.AccessRequests.CountAsync());
    }
}
