using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Storage;
using Microsoft.IdentityModel.Tokens;

namespace IdentityHub.Infrastructure.Oidc;

public sealed class OidcKeyFiles(string folder)
{
    public const string ManifestName = "keys.json";
    public const int KeySize = 3072;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string Folder => folder;

    private string ManifestPath => Path.Combine(folder, ManifestName);

    public IReadOnlyList<OidcKey>? Load()
    {
        if (!File.Exists(ManifestPath))
        {
            return HasManagedFiles()
                ? throw new InvalidOperationException(
                    $"The OIDC key folder has key files but no {ManifestName}. Restore it before starting the API.")
                : null;
        }

        var manifest = JsonSerializer.Deserialize<OidcKeyManifest>(File.ReadAllText(ManifestPath), Json);

        return (manifest?.Keys ?? []).Select(Read).ToList();
    }

    public void Save(IReadOnlyList<OidcKey> keys)
    {
        var manifest = new OidcKeyManifest(keys.Select(key => key.Metadata).ToList());
        PrivateFile.WriteAtomically(ManifestPath, JsonSerializer.Serialize(manifest, Json));
    }

    public OidcKey Create(OidcKeyType type, DateTime createdAt)
    {
        var rsa = RSA.Create(KeySize);
        var key = ToSecurityKey(rsa);
        var file = GetFileName(type, key.KeyId);

        Directory.CreateDirectory(folder);
        PrivateFile.WriteAtomically(Path.Combine(folder, file), rsa.ExportPkcs8PrivateKeyPem());

        return new OidcKey(new OidcKeyMetadata(key.KeyId, type, createdAt, OidcKeyStatus.Active, null, file), key);
    }

    public OidcKey? Import(OidcKeyType type, string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var key = ReadPem(path);
        var isInside = Path.GetDirectoryName(Path.GetFullPath(path)) == Path.GetFullPath(folder);
        var file = isInside ? Path.GetFileName(path) : GetFileName(type, key.KeyId);

        if (!isInside)
        {
            Directory.CreateDirectory(folder);
            PrivateFile.WriteAtomically(Path.Combine(folder, file), File.ReadAllText(path));
        }

        return new OidcKey(
            new OidcKeyMetadata(key.KeyId, type, File.GetLastWriteTimeUtc(path), OidcKeyStatus.Active, null, file), key);
    }

    public bool Exists(OidcKey key) => File.Exists(GetPath(key.Metadata));

    public void Delete(OidcKey key) => File.Delete(GetPath(key.Metadata));

    private static string GetFileName(OidcKeyType type, string id) => $"{type.ToString().ToLowerInvariant()}-{id}.pem";

    private bool HasManagedFiles() =>
        Directory.Exists(folder)
        && Enum.GetValues<OidcKeyType>().Any(type => Directory.EnumerateFiles(folder, GetFileName(type, "*")).Any());

    private string GetPath(OidcKeyMetadata metadata) => Path.Combine(folder, Path.GetFileName(metadata.File));

    private OidcKey Read(OidcKeyMetadata metadata)
    {
        var path = GetPath(metadata);

        return File.Exists(path)
            ? new OidcKey(metadata, ReadPem(path))
            : throw new InvalidOperationException(
                $"The {metadata.Status} OIDC key {metadata.Id} is listed in {ManifestName}, but its file is missing.");
    }

    private static RsaSecurityKey ReadPem(string path)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(path));

        return ToSecurityKey(rsa);
    }

    private static RsaSecurityKey ToSecurityKey(RSA rsa)
    {
        var key = new RsaSecurityKey(rsa);
        key.KeyId = Base64UrlEncoder.Encode(key.ComputeJwkThumbprint());

        return key;
    }
}
