using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace IdentityHub.Infrastructure.Identity;

public sealed class TotpKeyCipher(IDataProtectionProvider provider)
{
    public const string Purpose = "IdentityHub.TotpKey.v1";
    public const string Prefix = "enc:v1:";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public static bool IsProtected(string? stored) =>
        stored is not null && stored.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string key) => Prefix + protector.Protect(key);

    public bool TryReveal(string? stored, out string? key)
    {
        if (!IsProtected(stored))
        {
            key = stored;
            return true;
        }

        try
        {
            key = protector.Unprotect(stored![Prefix.Length..]);
            return true;
        }
        catch (CryptographicException)
        {
            key = null;
            return false;
        }
    }
}
