using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record OidcClientSecretResponse(OidcClientDto Client, string? Secret);
