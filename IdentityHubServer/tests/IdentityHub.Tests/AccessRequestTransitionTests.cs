using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Tests;

public class AccessRequestTransitionTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static AccessRequest Pending() =>
        AccessRequest.Create(Guid.NewGuid(), "requester", "requester@example.test", "role", "Role", 4, "Investigating incident 42", Now);

    private static AccessRequest Approved()
    {
        var request = Pending();
        Assert.True(request.Approve("decider", "decider@example.test", null, 2, Now));
        return request;
    }

    [Fact]
    public void Create_StartsPendingWithTheGivenValues()
    {
        var request = Pending();

        Assert.Equal(AccessRequestStatus.Pending, request.Status);
        Assert.Equal(Now, request.CreatedAt);
        Assert.Equal(4, request.RequestedHours);
        Assert.Null(request.DecidedAt);
        Assert.Null(request.GrantExpiresAt);
    }

    [Theory]
    [InlineData(0, "Investigating incident 42")]
    [InlineData(73, "Investigating incident 42")]
    [InlineData(2, "too short")]
    public void Create_OutsideTheHandlerLimits_Throws(int hours, string reason)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AccessRequest.Create(Guid.NewGuid(), "requester", "r@example.test", "role", "Role", hours, reason, Now));
    }

    [Fact]
    public void Create_WithoutIds_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            AccessRequest.Create(Guid.Empty, "requester", "r@example.test", "role", "Role", 2, "Investigating incident 42", Now));
        Assert.Throws<ArgumentException>(() =>
            AccessRequest.Create(Guid.NewGuid(), " ", "r@example.test", "role", "Role", 2, "Investigating incident 42", Now));
        Assert.Throws<ArgumentException>(() =>
            AccessRequest.Create(Guid.NewGuid(), "requester", "r@example.test", "", "Role", 2, "Investigating incident 42", Now));
    }

    [Fact]
    public void Approve_FromPending_GrantsForTheGivenHours()
    {
        var request = Approved();

        Assert.Equal(AccessRequestStatus.Approved, request.Status);
        Assert.Equal(Now, request.GrantStartsAt);
        Assert.Equal(Now.AddHours(2), request.GrantExpiresAt);
        Assert.Equal("decider", request.DeciderId);
        Assert.True(request.IsActive(Now.AddHours(1)));
    }

    [Fact]
    public void Deny_FromPending_RecordsTheDecision()
    {
        var request = Pending();

        Assert.True(request.Deny("decider", null, "Not needed", Now));
        Assert.Equal(AccessRequestStatus.Denied, request.Status);
        Assert.Equal("Not needed", request.DecisionNote);
        Assert.Null(request.GrantExpiresAt);
    }

    [Fact]
    public void Cancel_FromPending_EndsTheRequest()
    {
        var request = Pending();

        Assert.True(request.Cancel(Now));
        Assert.Equal(AccessRequestStatus.Cancelled, request.Status);
        Assert.Equal(Now, request.EndedAt);
    }

    [Fact]
    public void Revoke_AnActiveGrant_EndsItAndKeepsTheNoteWhenGiven()
    {
        var withNote = Approved();
        var withoutNote = Approved();

        Assert.True(withNote.Revoke("Incident closed", Now.AddHours(1)));
        Assert.True(withoutNote.Revoke(null, Now.AddHours(1)));

        Assert.Equal(AccessRequestStatus.Revoked, withNote.Status);
        Assert.Equal(Now.AddHours(1), withNote.EndedAt);
        Assert.Equal("Incident closed", withNote.DecisionNote);
        Assert.Null(withoutNote.DecisionNote);
    }

    public static TheoryData<string> Decided => ["approved", "denied", "cancelled", "revoked"];

    private static AccessRequest InState(string state)
    {
        var request = Pending();
        switch (state)
        {
            case "approved":
                request.Approve("decider", null, null, 2, Now);
                break;
            case "denied":
                request.Deny("decider", null, "Not needed", Now);
                break;
            case "cancelled":
                request.Cancel(Now);
                break;
            case "revoked":
                request.Approve("decider", null, null, 2, Now);
                request.Revoke(null, Now.AddMinutes(1));
                break;
        }

        return request;
    }

    [Theory]
    [MemberData(nameof(Decided))]
    public void PendingTransitions_OutsidePending_AreRefusedAndChangeNothing(string state)
    {
        var request = InState(state);
        var status = request.Status;
        var decidedAt = request.DecidedAt;
        var endedAt = request.EndedAt;
        var expiresAt = request.GrantExpiresAt;

        Assert.False(request.Approve("other", null, null, 1, Now.AddHours(1)));
        Assert.False(request.Deny("other", null, "Too late", Now.AddHours(1)));
        Assert.False(request.Cancel(Now.AddHours(1)));

        Assert.Equal(status, request.Status);
        Assert.Equal(decidedAt, request.DecidedAt);
        Assert.Equal(endedAt, request.EndedAt);
        Assert.Equal(expiresAt, request.GrantExpiresAt);
        Assert.NotEqual("other", request.DeciderId);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("denied")]
    [InlineData("cancelled")]
    [InlineData("revoked")]
    public void Revoke_WithoutAnActiveGrant_IsRefused(string state)
    {
        var request = InState(state);
        var status = request.Status;
        var endedAt = request.EndedAt;

        Assert.False(request.Revoke("note", Now.AddMinutes(30)));
        Assert.Equal(status, request.Status);
        Assert.Equal(endedAt, request.EndedAt);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Revoke_OutsideTheGrantWindow_IsRefused(int hoursFromStart)
    {
        var request = Approved();

        Assert.False(request.Revoke(null, Now.AddHours(hoursFromStart)));
        Assert.Equal(AccessRequestStatus.Approved, request.Status);
        Assert.Null(request.EndedAt);
    }
}
