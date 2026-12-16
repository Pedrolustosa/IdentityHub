using System.Linq.Expressions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class RefreshTokenRepository(AppDbContext context, TimeProvider timeProvider) : IRefreshTokenRepository
{
    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        await context.RefreshTokens.AddAsync(token, cancellationToken);
    }

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return context.RefreshTokens.FirstOrDefaultAsync(item => item.TokenHash == tokenHash, cancellationToken);
    }

    public Task<RefreshToken?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.RefreshTokens.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
    }

    public async Task<RefreshToken?> GetSessionTipAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        return await context.RefreshTokens
            .Where(item => item.SessionId == sessionId && item.RevokedAt == null && item.ExpiresAt > now)
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken)
    {
        return RevokeAsync(item => item.UserId == userId, cancellationToken);
    }

    public Task RevokeAllAsync(Guid? exceptSessionId, CancellationToken cancellationToken)
    {
        return RevokeAsync(item => exceptSessionId == null || item.SessionId != exceptSessionId, cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(string userId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        return await context.RefreshTokens
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.RevokedAt == null && item.ExpiresAt > now)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> RevokeSessionAsync(string userId, Guid sessionId, CancellationToken cancellationToken)
    {
        return await RevokeAsync(item => item.UserId == userId && item.SessionId == sessionId, cancellationToken) > 0;
    }

    public Task RevokeOtherSessionsAsync(string userId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        return RevokeAsync(item => item.UserId == userId && item.SessionId != currentSessionId, cancellationToken);
    }

    public async Task<int> DeleteStaleAsync(DateTime cutoffUtc, int batchSize, CancellationToken cancellationToken)
    {
        var ids = await context.RefreshTokens
            .Where(item =>
                (item.ExpiresAt < cutoffUtc) ||
                (item.RevokedAt != null && item.RevokedAt < cutoffUtc))
            .OrderBy(item => item.ExpiresAt)
            .Select(item => item.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (ids.Count == 0)
        {
            return 0;
        }

        return await context.RefreshTokens
            .Where(item => ids.Contains(item.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();

            return false;
        }
    }

    private Task<int> RevokeAsync(Expression<Func<RefreshToken, bool>> filter, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        return context.RefreshTokens
            .Where(filter)
            .Where(item => item.RevokedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    }
}
