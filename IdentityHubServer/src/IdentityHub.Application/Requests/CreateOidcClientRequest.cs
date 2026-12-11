using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record CreateOidcClientRequest(
    [Required, StringLength(64, MinimumLength = 3), RegularExpression("^[a-z0-9_-]+$")] string ClientId,
    [Required, StringLength(80, MinimumLength = 3)] string DisplayName,
    OidcClientType Type,
    [Required] IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string>? PostLogoutRedirectUris,
    IReadOnlyList<string>? AllowedScopes,
    OidcConsentType ConsentType = OidcConsentType.Explicit);
