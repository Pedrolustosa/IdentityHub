using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IOidcConsentService
{
    Task<bool> HasPermanentAuthorizationAsync(
        string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken);
    Task GrantAsync(string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken);
    Task<IReadOnlyList<OidcAuthorizationDto>> ListForUserAsync(string userId, CancellationToken cancellationToken);
    Task<OidcAuthorizationDto?> RevokeAsync(string userId, string authorizationId, CancellationToken cancellationToken);
}
