using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record OidcKeysResponse(IReadOnlyList<OidcKeyDto> Keys, int RetentionDays);
