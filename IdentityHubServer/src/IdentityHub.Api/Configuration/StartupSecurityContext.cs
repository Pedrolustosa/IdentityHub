using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Api.Configuration;

public sealed record StartupSecurityContext(
    IConfiguration Configuration,
    bool IsDevelopment,
    bool AdminExists,
    PasswordOptions PasswordPolicy,
    IReadOnlySet<string>? ForbiddenHashes = null)
{
    public bool IsForbidden(string value) =>
        ForbiddenSecrets.Contains(value, ForbiddenHashes ?? ForbiddenSecrets.Sha256Hashes);
}
