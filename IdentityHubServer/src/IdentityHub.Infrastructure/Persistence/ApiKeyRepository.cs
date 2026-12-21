using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class ApiKeyRepository(AppDbContext context) : IApiKeyRepository
{
    public async Task AddAsync(ApiKey apiKey, CancellationToken cancellationToken)
    {
        await context.ApiKeys.AddAsync(apiKey, cancellationToken);
    }

    public Task<ApiKey?> GetByHashAsync(string keyHash, CancellationToken cancellationToken)
    {
        return context.ApiKeys.FirstOrDefaultAsync(item => item.KeyHash == keyHash, cancellationToken);
    }

    public Task<ApiKey?> GetForUserAsync(Guid id, string userId, CancellationToken cancellationToken)
    {
        return context.ApiKeys.FirstOrDefaultAsync(item => item.Id == id && item.UserId == userId, cancellationToken);
    }

    public async Task<IReadOnlyList<ApiKey>> ListByUserAsync(string userId, CancellationToken cancellationToken)
    {
        return await context.ApiKeys
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveAsync(string userId, DateTime now, CancellationToken cancellationToken)
    {
        return ActiveFor(userId, now).CountAsync(cancellationToken);
    }

    public Task<bool> ActiveNameExistsAsync(string userId, string name, DateTime now, CancellationToken cancellationToken)
    {
        var normalized = name.ToLower();

        return ActiveFor(userId, now).AnyAsync(item => item.Name.ToLower() == normalized, cancellationToken);
    }

    public Task<int> RevokeAllByUserAsync(string userId, DateTime now, CancellationToken cancellationToken)
    {
        return RevokeAsync(ActiveFor(userId, now), now, cancellationToken);
    }

    public Task<int> RevokeAllAsync(DateTime now, CancellationToken cancellationToken)
    {
        return RevokeAsync(Active(now), now, cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return context.SaveChangesAsync(cancellationToken);
    }

    private static Task<int> RevokeAsync(IQueryable<ApiKey> keys, DateTime now, CancellationToken cancellationToken)
    {
        return keys.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    }

    private IQueryable<ApiKey> ActiveFor(string userId, DateTime now)
    {
        return Active(now).Where(item => item.UserId == userId);
    }

    private IQueryable<ApiKey> Active(DateTime now)
    {
        return context.ApiKeys.Where(item => item.RevokedAt == null && (item.ExpiresAt == null || item.ExpiresAt > now));
    }
}
