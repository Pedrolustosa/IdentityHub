using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Oidc;

public static class OidcKeyLoader
{
    private const int KeySize = 2048;

    public static RsaSecurityKey LoadOrCreate(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (!File.Exists(fullPath))
        {
            using var generated = RSA.Create(KeySize);
            var temporary = $"{fullPath}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temporary, generated.ExportPkcs8PrivateKeyPem());

            try
            {
                File.Move(temporary, fullPath, overwrite: false);
            }
            catch (IOException)
            {
                File.Delete(temporary);
            }
        }

        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(fullPath));

        var key = new RsaSecurityKey(rsa);
        key.KeyId = Base64UrlEncoder.Encode(key.ComputeJwkThumbprint());
        return key;
    }
}
