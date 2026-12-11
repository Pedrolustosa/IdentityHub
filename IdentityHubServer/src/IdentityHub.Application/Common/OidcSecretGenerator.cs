using System.Buffers.Text;
using System.Security.Cryptography;

namespace IdentityHub.Application.Common;

public static class OidcSecretGenerator
{
    public const int ByteLength = 48;

    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));
}
