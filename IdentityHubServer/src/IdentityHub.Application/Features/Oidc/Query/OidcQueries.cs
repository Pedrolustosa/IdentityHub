using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Features.Oidc.Query;

public record ListClientsQuery;

public record ListOidcKeysQuery;

public record GetClientQuery(string Id);

public record GetAuthorizeInfoQuery(string UserId, AuthorizeRequestDto Request);

public record ListMyAuthorizationsQuery(string UserId);
