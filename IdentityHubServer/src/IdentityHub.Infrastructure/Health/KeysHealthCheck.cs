using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Health;

public class KeysHealthCheck(IOptions<JwtSettings> jwt, OidcKeyStore oidc) : ReadinessCheck
{
    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(
            string.IsNullOrWhiteSpace(jwt.Value.Key) ? "There is no active JWT key."
            : oidc.HasActiveKeys() ? null
            : "An active OIDC key is missing.");
    }
}
