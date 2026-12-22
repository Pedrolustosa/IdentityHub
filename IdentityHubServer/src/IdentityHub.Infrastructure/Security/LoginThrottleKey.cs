using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace IdentityHub.Infrastructure.Security;

public sealed class LoginThrottleKey
{
    public const string Purpose = "IdentityHub.LoginThrottle.v1";
    public const string FileName = "login-throttle.key";
    private const int KeyLength = 32;

    private readonly Lazy<byte[]> key;

    public LoginThrottleKey(IDataProtectionProvider provider, DataProtectionPaths paths)
    {
        var protector = provider.CreateProtector(Purpose);
        var file = Path.Combine(paths.KeysPath, FileName);
        key = new Lazy<byte[]>(() => Load(protector, file));
    }

    public string Hash(string value) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(key.Value, System.Text.Encoding.UTF8.GetBytes(value)));

    private static byte[] Load(IDataProtector protector, string file)
    {
        if (File.Exists(file))
        {
            try
            {
                var stored = protector.Unprotect(File.ReadAllBytes(file));

                if (stored.Length == KeyLength)
                {
                    return stored;
                }
            }
            catch (CryptographicException)
            {
            }
        }

        var fresh = RandomNumberGenerator.GetBytes(KeyLength);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(temporary, protector.Protect(fresh));
        File.Move(temporary, file, overwrite: true);
        DataProtectionSetup.RestrictKeyFiles(Path.GetDirectoryName(file)!);

        return fresh;
    }
}
