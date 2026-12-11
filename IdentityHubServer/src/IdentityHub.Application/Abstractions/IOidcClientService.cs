using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IOidcClientService
{
    string Issuer { get; }
    Task<IReadOnlyList<OidcClientDto>> ListAsync(CancellationToken cancellationToken);
    Task<OidcClientDto?> GetAsync(string id, CancellationToken cancellationToken);
    Task<OidcClientDto?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken);
    Task<OidcClientDto> CreateAsync(OidcClientData data, string? secret, CancellationToken cancellationToken);
    Task<OidcClientDto?> UpdateAsync(string id, OidcClientData data, CancellationToken cancellationToken);
    Task<bool> SetSecretAsync(string id, string secret, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);
}
