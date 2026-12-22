using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Security;

public sealed class LoginThrottleKey
{
    public const string Purpose = "IdentityHub.LoginThrottle.v1";
    public const string FileName = "login-throttle.key";
    public const string Regenerated = "LOGIN_THROTTLE_KEY_REGENERATED";
    public const string InvalidLength = "InvalidLength";
    private const int KeyLength = 32;

    private readonly Lazy<byte[]> key;

    public LoginThrottleKey(
        IDataProtectionProvider provider, DataProtectionPaths paths, ILogger<LoginThrottleKey> logger)
    {
        var protector = provider.CreateProtector(Purpose);
        var file = Path.Combine(paths.KeysPath, FileName);
        key = new Lazy<byte[]>(() => Load(protector, file, logger));
    }

    public string Hash(string value) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(key.Value, System.Text.Encoding.UTF8.GetBytes(value)));

    private static byte[] Load(IDataProtector protector, string file, ILogger logger)
    {
        if (File.Exists(file))
        {
            string reason;

            try
            {
                var stored = protector.Unprotect(File.ReadAllBytes(file));

                if (stored.Length == KeyLength)
                {
                    return stored;
                }

                reason = InvalidLength;
            }
            catch (CryptographicException exception)
            {
                reason = exception.GetType().Name;
            }

            logger.LogWarning(Regenerated + " reason={Reason}", reason);
        }

        var fresh = RandomNumberGenerator.GetBytes(KeyLength);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(temporary, protector.Protect(fresh));
        File.Move(temporary, file, overwrite: true);
        DataProtectionSetup.RestrictKeyFiles(Path.GetDirectoryName(file)!, logger);

        return fresh;
    }
}
