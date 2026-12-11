using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record OidcClientData(
    string ClientId,
    string DisplayName,
    OidcClientType Type,
    OidcConsentType ConsentType,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<string> AllowedScopes);
