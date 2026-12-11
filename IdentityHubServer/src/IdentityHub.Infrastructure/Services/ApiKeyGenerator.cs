using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Infrastructure.Services;

public class ApiKeyGenerator : IApiKeyGenerator
{
    public const string KeyPrefix = "ihk_";
    private const int RandomBytes = 30;
    private const int PrefixLength = 8;

    public GeneratedApiKey Generate()
    {
        var key = KeyPrefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RandomBytes));

        return new GeneratedApiKey(key, key[..PrefixLength], ComputeHash(key));
    }

    public string ComputeHash(string key)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }
}
