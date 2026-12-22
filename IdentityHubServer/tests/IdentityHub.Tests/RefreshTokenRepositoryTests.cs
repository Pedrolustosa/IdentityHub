using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Tests;

public sealed class RefreshTokenRepositoryTests : IDisposable
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly AppDbContext context;
    private readonly RefreshTokenRepository repository;

    public RefreshTokenRepositoryTests()
    {
        connection.Open();
        context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        context.Database.EnsureCreated();
        repository = new RefreshTokenRepository(context, TimeProvider.System);
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private RefreshToken Add(string userId, Guid sessionId, DateTime? revokedAt = null, int expiresInDays = 7)
    {
        if (context.Users.Local.All(user => user.Id != userId) && !context.Users.Any(user => user.Id == userId))
        {
            context.Users.Add(new ApplicationUser { Id = userId, UserName = userId, FullName = userId });
        }

        var token = TestEntities.RefreshToken(
            id: Guid.NewGuid(),
            userId: userId,
            sessionId: sessionId,
            tokenHash: IdentityHub.Domain.Security.RefreshTokenHasher.Hash(Guid.NewGuid().ToString()),
            createdAt: DateTime.UtcNow.AddDays(-1),
            lastUsedAt: DateTime.UtcNow,
            expiresAt: DateTime.UtcNow.AddDays(expiresInDays),
            revokedAt: revokedAt);

        context.RefreshTokens.Add(token);
        return token;
    }

    private async Task<DateTime?> RevokedAtAsync(RefreshToken token) =>
        (await context.RefreshTokens.AsNoTracking().SingleAsync(item => item.Id == token.Id)).RevokedAt;

    [Fact]
    public async Task GetActiveByUser_ReturnsOnlyActiveTokensOfTheUser()
    {
        var active = Add("user-1", Guid.NewGuid());
        Add("user-1", Guid.NewGuid(), revokedAt: DateTime.UtcNow);
        Add("user-1", Guid.NewGuid(), expiresInDays: -1);
        Add("user-2", Guid.NewGuid());
        await context.SaveChangesAsync();

        var tokens = await repository.GetActiveByUserAsync("user-1", CancellationToken.None);

        Assert.Equal(active.Id, Assert.Single(tokens).Id);
    }

    [Fact]
    public async Task RevokeSession_FromAnotherUser_ReturnsFalseAndChangesNothing()
    {
        var sessionId = Guid.NewGuid();
        var token = Add("user-2", sessionId);
        await context.SaveChangesAsync();

        var revoked = await repository.RevokeSessionAsync("user-1", sessionId, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        Assert.False(revoked);
        Assert.Null(await RevokedAtAsync(token));
    }

    [Fact]
    public async Task RevokeSession_Own_RevokesEveryTokenOfTheChain()
    {
        var sessionId = Guid.NewGuid();
        Add("user-1", sessionId);
        Add("user-1", sessionId);
        var other = Add("user-1", Guid.NewGuid());
        await context.SaveChangesAsync();

        var revoked = await repository.RevokeSessionAsync("user-1", sessionId, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        Assert.True(revoked);
        Assert.All(
            await context.RefreshTokens.AsNoTracking().Where(item => item.SessionId == sessionId).ToListAsync(),
            item => Assert.NotNull(item.RevokedAt));
        Assert.Null(await RevokedAtAsync(other));
    }

    [Fact]
    public async Task RevokeOtherSessions_KeepsCurrentSessionActive()
    {
        var current = Guid.NewGuid();
        var currentToken = Add("user-1", current);
        var otherA = Add("user-1", Guid.NewGuid());
        var otherB = Add("user-1", Guid.NewGuid());
        var foreign = Add("user-2", Guid.NewGuid());
        await context.SaveChangesAsync();

        await repository.RevokeOtherSessionsAsync("user-1", current, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        Assert.Null(await RevokedAtAsync(currentToken));
        Assert.NotNull(await RevokedAtAsync(otherA));
        Assert.NotNull(await RevokedAtAsync(otherB));
        Assert.Null(await RevokedAtAsync(foreign));
    }

    [Fact]
    public async Task GetByHash_ReturnsTheMatchingToken()
    {
        var token = Add("user-1", Guid.NewGuid());
        await context.SaveChangesAsync();

        var found = await repository.GetByHashAsync(token.TokenHash, CancellationToken.None);

        Assert.Equal(token.Id, found!.Id);
    }

    [Fact]
    public async Task GetSessionTip_ReturnsTheNewestActiveToken()
    {
        var sessionId = Guid.NewGuid();
        var older = Add("user-1", sessionId);
        older.Set(item => item.CreatedAt, DateTime.UtcNow.AddHours(-2));
        var newer = Add("user-1", sessionId);
        newer.Set(item => item.CreatedAt, DateTime.UtcNow.AddHours(-1));
        Add("user-1", sessionId, revokedAt: DateTime.UtcNow);
        await context.SaveChangesAsync();

        var tip = await repository.GetSessionTipAsync(sessionId, CancellationToken.None);

        Assert.Equal(newer.Id, tip!.Id);
    }

    [Fact]
    public async Task DeleteStale_RemovesOldExpiredAndRevokedInBatchesAndKeepsActive()
    {
        var now = DateTime.UtcNow;
        var active = Add("user-1", Guid.NewGuid());
        active.Set(item => item.IpAddress, "203.0.113.1");
        active.Set(item => item.UserAgent, "active-agent");
        var recentRevoked = Add("user-1", Guid.NewGuid(), revokedAt: now.AddDays(-2));
        recentRevoked.Set(item => item.IpAddress, "203.0.113.2");
        var oldRevoked = Add("user-1", Guid.NewGuid(), revokedAt: now.AddDays(-40));
        oldRevoked.Set(item => item.IpAddress, "203.0.113.3");
        oldRevoked.Set(item => item.UserAgent, "old-agent");
        var oldExpired = Add("user-1", Guid.NewGuid(), expiresInDays: -40);
        oldExpired.Set(item => item.IpAddress, "203.0.113.4");
        await context.SaveChangesAsync();

        var first = await repository.DeleteStaleAsync(now.AddDays(-30), 1, CancellationToken.None);
        var second = await repository.DeleteStaleAsync(now.AddDays(-30), 1, CancellationToken.None);
        var third = await repository.DeleteStaleAsync(now.AddDays(-30), 1, CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal(0, third);
        Assert.Equal(2, await context.RefreshTokens.CountAsync());
        Assert.Contains(await context.RefreshTokens.ToListAsync(), item => item.Id == active.Id);
        Assert.Contains(await context.RefreshTokens.ToListAsync(), item => item.Id == recentRevoked.Id);
        Assert.DoesNotContain(await context.RefreshTokens.ToListAsync(), item => item.Id == oldRevoked.Id);
        Assert.DoesNotContain(await context.RefreshTokens.ToListAsync(), item => item.Id == oldExpired.Id);
        Assert.DoesNotContain(await context.RefreshTokens.Select(item => item.IpAddress).ToListAsync(), value => value == "203.0.113.3");
        Assert.DoesNotContain(await context.RefreshTokens.Select(item => item.UserAgent).ToListAsync(), value => value == "old-agent");
    }
}
