using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Abstractions;

public interface IApiKeyRepository
{
    Task AddAsync(ApiKey apiKey, CancellationToken cancellationToken);
    Task<ApiKey?> GetByHashAsync(string keyHash, CancellationToken cancellationToken);
    Task<ApiKey?> GetForUserAsync(Guid id, string userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ApiKey>> ListByUserAsync(string userId, CancellationToken cancellationToken);
    Task<int> CountActiveAsync(string userId, DateTime now, CancellationToken cancellationToken);
    Task<bool> ActiveNameExistsAsync(string userId, string name, DateTime now, CancellationToken cancellationToken);
    Task<int> RevokeAllByUserAsync(string userId, DateTime now, CancellationToken cancellationToken);
    Task<int> RevokeAllAsync(DateTime now, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
