namespace IdentityHub.Application.Dtos;

public record OidcAuthorizationDto(
    string Id, string ClientId, string ClientName, IReadOnlyList<string> Scopes, DateTimeOffset? CreatedAt);
