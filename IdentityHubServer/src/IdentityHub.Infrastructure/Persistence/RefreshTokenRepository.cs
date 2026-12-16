using System.Linq.Expressions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class RefreshTokenRepository(AppDbContext context) : IRefreshTokenRepository
{
    public async Task AddAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        await context.RefreshTokens.AddAsync(token, cancellationToken);
    }

    public Task<RefreshToken?> GetByTokenAsync(string token, CancellationToken cancellationToken)
    {
        return context.RefreshTokens.FirstOrDefaultAsync(item => item.Token == token, cancellationToken);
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
        var now = DateTime.UtcNow;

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
        var now = DateTime.UtcNow;

        return context.RefreshTokens
            .Where(filter)
            .Where(item => item.RevokedAt == null && item.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    }
}
