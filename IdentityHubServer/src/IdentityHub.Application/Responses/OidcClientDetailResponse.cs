using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record OidcClientDetailResponse(OidcClientDto Client, string Issuer, string DiscoveryUrl);
