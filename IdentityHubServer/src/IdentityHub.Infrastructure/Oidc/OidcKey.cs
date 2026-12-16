using IdentityHub.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Oidc;

public sealed record OidcKeyMetadata(
    string Id, OidcKeyType Type, DateTime CreatedAt, OidcKeyStatus Status, DateTime? RetiredAt, string File);

public sealed record OidcKeyManifest(IReadOnlyList<OidcKeyMetadata> Keys);

public sealed record OidcKey(OidcKeyMetadata Metadata, RsaSecurityKey Key);
