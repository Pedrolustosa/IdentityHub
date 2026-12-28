using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Tests;

internal static class TestTokens
{
    public static string Forge(
        string token, string algorithm, string? keyId, string? key, Action<JsonObject>? change = null)
    {
        var header = new JsonObject { ["alg"] = algorithm, ["typ"] = "JWT" };

        if (keyId is not null)
        {
            header["kid"] = keyId;
        }

        var payload = Payload(token);
        change?.Invoke(payload);
        var content = $"{Encode(header)}.{Encode(payload)}";

        return $"{content}.{Sign(algorithm, key, content)}";
    }

    public static string WithPayload(string token, Action<JsonObject> change)
    {
        var parts = token.Split('.');
        var payload = Payload(token);
        change(payload);

        return $"{parts[0]}.{Encode(payload)}.{parts[2]}";
    }

    private static JsonObject Payload(string token) =>
        JsonNode.Parse(Base64UrlEncoder.Decode(token.Split('.')[1]))!.AsObject();

    private static string Encode(JsonObject value) => Base64UrlEncoder.Encode(value.ToJsonString());

    private static string Sign(string algorithm, string? key, string content)
    {
        var secret = Encoding.UTF8.GetBytes(key ?? string.Empty);
        var data = Encoding.UTF8.GetBytes(content);

        return algorithm switch
        {
            SecurityAlgorithms.HmacSha256 => Base64UrlEncoder.Encode(HMACSHA256.HashData(secret, data)),
            SecurityAlgorithms.HmacSha384 => Base64UrlEncoder.Encode(HMACSHA384.HashData(secret, data)),
            SecurityAlgorithms.HmacSha512 => Base64UrlEncoder.Encode(HMACSHA512.HashData(secret, data)),
            _ => string.Empty
        };
    }
}
