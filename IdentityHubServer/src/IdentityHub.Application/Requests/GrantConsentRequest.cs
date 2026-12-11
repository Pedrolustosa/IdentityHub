using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record GrantConsentRequest(
    [Required, StringLength(64)] string ClientId,
    [Required] IReadOnlyList<string> Scopes);
