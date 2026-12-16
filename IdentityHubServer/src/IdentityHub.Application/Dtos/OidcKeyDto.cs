using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record OidcKeyDto(string Id, OidcKeyType Type, DateTime CreatedAt, OidcKeyStatus Status, DateTime? RetiredAt);
