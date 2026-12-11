using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record UpdateOidcClientRequest(
    [Required, StringLength(80, MinimumLength = 3)] string DisplayName,
    [Required] IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string>? PostLogoutRedirectUris,
    IReadOnlyList<string>? AllowedScopes,
    OidcConsentType ConsentType = OidcConsentType.Explicit);
