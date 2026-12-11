using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record AuthorizeInfoResponse(string ClientId, string ClientName, IReadOnlyList<OidcScopeDto> Scopes, bool ConsentRequired);
