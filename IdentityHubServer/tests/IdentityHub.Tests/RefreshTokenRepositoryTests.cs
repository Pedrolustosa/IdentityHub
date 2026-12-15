using IdentityHub.Domain.Entities;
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
        repository = new RefreshTokenRepository(context);
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private RefreshToken Add(string userId, Guid sessionId, DateTime? revokedAt = null, int expiresInDays = 7)
    {
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            SessionId = sessionId,
            Token = Guid.NewGuid().ToString(),
            CreatedAt = DateTime.UtcNow.AddDays(-1),
            LastUsedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(expiresInDays),
            RevokedAt = revokedAt
        };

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
}
