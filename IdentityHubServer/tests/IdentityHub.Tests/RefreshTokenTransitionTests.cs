using IdentityHub.Domain.Entities;

namespace IdentityHub.Tests;

public class RefreshTokenTransitionTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static RefreshToken Fresh() =>
        RefreshToken.Issue(Guid.NewGuid(), "user-1", new string('a', 64), Now, Now.AddDays(7));

    [Fact]
    public void Issue_KeepsTheHashAndStartsActive()
    {
        var token = Fresh();

        Assert.Equal(new string('a', 64), token.TokenHash);
        Assert.True(token.IsActive(Now));
        Assert.False(token.IsActive(Now.AddDays(7)));
        Assert.False(token.WasRotated);
    }

    [Fact]
    public void Issue_WithInvalidValues_Throws()
    {
        Assert.Throws<ArgumentException>(() => RefreshToken.Issue(Guid.Empty, "user-1", "hash", Now, Now.AddDays(1)));
        Assert.Throws<ArgumentException>(() => RefreshToken.Issue(Guid.NewGuid(), " ", "hash", Now, Now.AddDays(1)));
        Assert.Throws<ArgumentException>(() => RefreshToken.Issue(Guid.NewGuid(), "user-1", "", Now, Now.AddDays(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefreshToken.Issue(Guid.NewGuid(), "user-1", "hash", Now, Now));
    }

    [Fact]
    public void AttachSession_SetsTheSessionData()
    {
        var token = Fresh();
        var sessionId = Guid.NewGuid();

        token.AttachSession(sessionId, Now.AddDays(-1), Now, "agent", "203.0.113.10");

        Assert.Equal(sessionId, token.SessionId);
        Assert.Equal(Now.AddDays(-1), token.CreatedAt);
        Assert.Equal(Now, token.LastUsedAt);
        Assert.Equal("agent", token.UserAgent);
        Assert.Equal("203.0.113.10", token.IpAddress);
    }

    [Fact]
    public void MarkReplaced_WhileActive_RotatesOnce()
    {
        var token = Fresh();
        var successor = Guid.NewGuid();

        Assert.True(token.MarkReplaced(successor, Now.AddHours(1)));
        Assert.False(token.MarkReplaced(Guid.NewGuid(), Now.AddHours(2)));

        Assert.Equal(successor, token.ReplacedByTokenId);
        Assert.Equal(Now.AddHours(1), token.ReplacedAt);
        Assert.Equal(Now.AddHours(1), token.RevokedAt);
        Assert.True(token.WasRotated);
    }

    [Fact]
    public void MarkReplaced_AfterRevokeOrExpiry_IsRefused()
    {
        var revoked = Fresh();
        revoked.Revoke(Now);
        var expired = Fresh();

        Assert.False(revoked.MarkReplaced(Guid.NewGuid(), Now.AddMinutes(1)));
        Assert.False(expired.MarkReplaced(Guid.NewGuid(), Now.AddDays(7)));

        Assert.Null(revoked.ReplacedByTokenId);
        Assert.Equal(Now, revoked.RevokedAt);
        Assert.Null(expired.RevokedAt);
        Assert.Null(expired.ReplacedAt);
    }

    [Fact]
    public void Revoke_OnlyTheFirstTimeChangesIt()
    {
        var token = Fresh();

        Assert.True(token.Revoke(Now));
        Assert.False(token.Revoke(Now.AddHours(1)));

        Assert.Equal(Now, token.RevokedAt);
        Assert.False(token.IsActive(Now));
    }

    [Fact]
    public void Revoke_AfterRotation_KeepsTheRotationTime()
    {
        var token = Fresh();
        token.MarkReplaced(Guid.NewGuid(), Now);

        Assert.False(token.Revoke(Now.AddHours(1)));
        Assert.Equal(Now, token.RevokedAt);
    }
}
