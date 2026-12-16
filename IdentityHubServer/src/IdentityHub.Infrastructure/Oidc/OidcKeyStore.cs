using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Oidc;

public sealed class OidcKeyStore : IOidcKeyManager
{
    private static readonly OidcKeyType[] Types = Enum.GetValues<OidcKeyType>();

    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly OidcSettings settings;
    private readonly OidcKeyChangeNotifier notifier;
    private readonly TimeProvider timeProvider;
    private readonly ILogger<OidcKeyStore> logger;
    private readonly OidcKeyFiles files;
    private readonly Lazy<IReadOnlyList<OidcKey>> initial;
    private volatile IReadOnlyList<OidcKey>? current;

    public OidcKeyStore(
        IHostEnvironment environment,
        IOptions<OidcSettings> options,
        OidcKeyChangeNotifier notifier,
        TimeProvider timeProvider,
        ILogger<OidcKeyStore> logger)
    {
        settings = options.Value;
        this.notifier = notifier;
        this.timeProvider = timeProvider;
        this.logger = logger;

        var signingPath = Path.Combine(environment.ContentRootPath, settings.SigningKeyPath);
        var encryptionPath = Path.Combine(environment.ContentRootPath, settings.EncryptionKeyPath);

        files = new OidcKeyFiles(string.IsNullOrWhiteSpace(settings.KeysPath)
            ? Path.GetDirectoryName(Path.GetFullPath(signingPath))!
            : Path.GetFullPath(Path.Combine(environment.ContentRootPath, settings.KeysPath)));
        initial = new Lazy<IReadOnlyList<OidcKey>>(() => LoadOrCreate(
            [(OidcKeyType.Signing, signingPath), (OidcKeyType.Encryption, encryptionPath)]));
    }

    public string Folder => files.Folder;

    public IReadOnlyList<OidcKey> Keys => current ?? initial.Value;

    public IReadOnlyList<OidcKey> Select(OidcKeyType type) => Keys
        .Where(key => key.Metadata.Type == type)
        .OrderBy(key => key.Metadata.Status)
        .ThenByDescending(key => key.Metadata.CreatedAt)
        .ToList();

    public bool HasActiveKeys() => Types.All(type =>
        Select(type).FirstOrDefault() is { Metadata.Status: OidcKeyStatus.Active } active && files.Exists(active));

    public OidcKeysResponse GetKeys() => new(
        Types.SelectMany(Select)
            .Select(key => key.Metadata)
            .Select(key => new OidcKeyDto(key.Id, key.Type, key.CreatedAt, key.Status, key.RetiredAt))
            .ToList(),
        settings.RetiredKeyRetentionDays);

    public async Task<IOidcKeyRotation> BeginRotationAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        var created = new List<OidcKey>();

        try
        {
            var before = Keys;
            var now = Now();

            await Task.Run(() => created.AddRange(Types.Select(type => files.Create(type, now))), cancellationToken);

            var retained = before.Select(key => key.Metadata.Status == OidcKeyStatus.Active
                ? key with { Metadata = key.Metadata with { Status = OidcKeyStatus.Retained, RetiredAt = now } }
                : key);

            return new Rotation(this, before, [.. created, .. retained], created);
        }
        catch (Exception)
        {
            DeleteFiles(created);
            gate.Release();

            throw;
        }
    }

    public async Task<int> RemoveExpiredAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);

        try
        {
            var limit = Now().AddDays(-settings.RetiredKeyRetentionDays);
            var expired = Keys
                .Where(key => key.Metadata.Status == OidcKeyStatus.Retained && key.Metadata.RetiredAt <= limit)
                .ToList();

            if (expired.Count == 0)
            {
                return 0;
            }

            var remaining = Keys.Except(expired).ToList();
            files.Save(remaining);
            Replace(remaining);
            DeleteFiles(expired);
            logger.LogInformation("OIDC_KEYS_REMOVED count={Count}", expired.Count);

            return expired.Count;
        }
        finally
        {
            gate.Release();
        }
    }

    private IReadOnlyList<OidcKey> LoadOrCreate((OidcKeyType Type, string Path)[] sources)
    {
        if (files.Load() is { } stored)
        {
            return Types.All(type => stored.Any(key =>
                key.Metadata.Type == type && key.Metadata.Status == OidcKeyStatus.Active))
                ? stored
                : throw new InvalidOperationException(
                    $"{OidcKeyFiles.ManifestName} must list an active signing key and an active encryption key.");
        }

        var created = new List<OidcKey>();
        var keys = new List<OidcKey>();

        try
        {
            foreach (var (type, path) in sources)
            {
                if (files.Import(type, path) is { } imported)
                {
                    keys.Add(imported);
                    continue;
                }

                created.Add(files.Create(type, Now()));
                keys.Add(created[^1]);
            }

            files.Save(keys);

            return keys;
        }
        catch (Exception)
        {
            DeleteFiles(created);

            throw;
        }
    }

    private void Replace(IReadOnlyList<OidcKey> keys)
    {
        current = keys;
        notifier.Notify();
    }

    private void DeleteFiles(IEnumerable<OidcKey> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                files.Delete(key);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(
                    "OIDC_KEY_FILE_NOT_REMOVED key={KeyId} exception={ExceptionType}",
                    key.Metadata.Id, exception.GetType().Name);
            }
        }
    }

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;

    private sealed class Rotation(
        OidcKeyStore store, IReadOnlyList<OidcKey> before, IReadOnlyList<OidcKey> after, IReadOnlyList<OidcKey> created)
        : IOidcKeyRotation
    {
        private bool saved;
        private bool applied;
        private bool disposed;

        public void Save()
        {
            saved = true;
            store.files.Save(after);
        }

        public void Apply()
        {
            applied = true;
            store.Replace(after);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;

            try
            {
                if (!applied)
                {
                    Revert();
                }
            }
            finally
            {
                store.gate.Release();
            }
        }

        private void Revert()
        {
            if (saved)
            {
                store.files.Save(before);
            }

            store.DeleteFiles(created);
        }
    }
}
