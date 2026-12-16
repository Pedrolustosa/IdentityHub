using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Abstractions;

public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken token, CancellationToken cancellationToken);
    Task<RefreshToken?> GetByTokenAsync(string token, CancellationToken cancellationToken);
    Task RevokeAllForUserAsync(string userId, CancellationToken cancellationToken);
    Task RevokeAllAsync(Guid? exceptSessionId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RefreshToken>> GetActiveByUserAsync(string userId, CancellationToken cancellationToken);
    Task<bool> RevokeSessionAsync(string userId, Guid sessionId, CancellationToken cancellationToken);
    Task RevokeOtherSessionsAsync(string userId, Guid currentSessionId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}
