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

    public async Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var tokens = await context.RefreshTokens
            .Where(item => item.UserId == userId && item.RevokedAt == null && item.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke();
        }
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
        var now = DateTime.UtcNow;

        var tokens = await context.RefreshTokens
            .Where(item => item.UserId == userId && item.SessionId == sessionId && item.RevokedAt == null && item.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke();
        }

        return tokens.Count > 0;
    }

    public async Task RevokeOtherSessionsAsync(string userId, Guid currentSessionId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var tokens = await context.RefreshTokens
            .Where(item => item.UserId == userId && item.SessionId != currentSessionId && item.RevokedAt == null && item.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke();
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return context.SaveChangesAsync(cancellationToken);
    }
}
