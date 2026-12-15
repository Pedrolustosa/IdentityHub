using System.Security.Cryptography;
using System.Text;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Audit;

public sealed class AuditKeyProvider(
    IOptions<AuditSettings> audit, IOptions<JwtSettings> jwt, IHostEnvironment environment)
{
    public const int KeySizeInBytes = 32;

    private static readonly byte[] DerivationInfo = "identityhub-audit"u8.ToArray();
    private readonly Lazy<byte[]> key = new(() => Load(audit.Value, jwt.Value, environment));

    public string KeyId => audit.Value.IntegrityKeyId;

    public byte[] Key => key.Value;

    private static byte[] Load(AuditSettings audit, JwtSettings jwt, IHostEnvironment environment)
    {
        if (!string.IsNullOrWhiteSpace(audit.IntegrityKey))
        {
            return Encoding.UTF8.GetBytes(audit.IntegrityKey);
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("Audit:IntegrityKey is required outside Development.");
        }

        if (string.IsNullOrWhiteSpace(jwt.Key))
        {
            throw new InvalidOperationException("Audit:IntegrityKey or Jwt:Key is required.");
        }

        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwt.Key), KeySizeInBytes, info: DerivationInfo);
    }
}
