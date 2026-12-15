using System.Security.Cryptography;
using System.Text;

namespace IdentityHub.Api.Configuration;

public static class ForbiddenSecrets
{
    public static readonly IReadOnlySet<string> Sha256Hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "666059bc37eb37ce1e18cd20379f886c1d5824d401029daf491a00c82639bb50",
        "e86f78a8a3caf0b60d8e74e5942aa6d86dc150cd3c03338aef25b7d2d7e3acc7",
        "d467bd0d0b2583425797d3066d4947bc15b9bb7fb6e514b8b06914ad01ed9ed0"
    };

    public static bool Contains(string value, IReadOnlySet<string> hashes)
    {
        var trimmed = value.Trim();

        return hashes.Contains(Hash(value))
            || hashes.Contains(Hash(trimmed))
            || hashes.Contains(Hash(trimmed.ToLowerInvariant()));
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
