using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using OpenIddict.Server;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Tests;

public sealed class OidcKeyRotationTests : IDisposable
{
    private readonly TemporaryFolder folder = new();
    private readonly ManualTimeProvider time = new(DateTime.UtcNow);
    private readonly CapturingLoggerProvider logs = new();

    public void Dispose() => folder.Dispose();

    private OidcKeyStore CreateStore(OidcSettings? settings = null) => new(
        Mock.Of<IHostEnvironment>(item => item.ContentRootPath == folder.Root),
        Options.Create(settings ?? new OidcSettings { KeysPath = "keys" }),
        new OidcKeyChangeNotifier(),
        time,
        new LoggerFactory([logs]).CreateLogger<OidcKeyStore>());

    private static async Task RotateAsync(OidcKeyStore store)
    {
        using var rotation = await store.BeginRotationAsync(CancellationToken.None);
        rotation.Save();
        rotation.Apply();
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password) =>
        (await ApiTestFactory.ReadAsync(await ApiTestFactory.LoginAsync(client, email, password)))
        .GetProperty("auth").GetProperty("accessToken").GetString()!;

    private List<string?> KeyFiles() =>
        Directory.GetFiles(folder.Combine("keys"), "*.pem").Select(Path.GetFileName).Order().ToList();

    [Fact]
    public async Task Rotation_CreatesPrivateKeysAndUpdatesTheManifestWithoutMaterial()
    {
        var store = CreateStore();
        var first = store.Select(OidcKeyType.Signing).Single();
        time.Advance(TimeSpan.FromMinutes(1));

        await RotateAsync(store);

        foreach (var type in Enum.GetValues<OidcKeyType>())
        {
            var keys = store.Select(type);
            Assert.Equal([OidcKeyStatus.Active, OidcKeyStatus.Retained], keys.Select(key => key.Metadata.Status));
            Assert.Null(keys[0].Metadata.RetiredAt);
            Assert.Equal(time.UtcNow, keys[1].Metadata.RetiredAt);
            Assert.Equal(3072, keys[0].Key.KeySize);
        }

        Assert.Equal(first.Metadata.Id, store.Select(OidcKeyType.Signing)[1].Metadata.Id);
        Assert.Equal(4, KeyFiles().Count);
        Assert.Empty(Directory.GetFiles(folder.Combine("keys"), "*.tmp"));

        var manifest = await File.ReadAllTextAsync(folder.Combine("keys", "keys.json"));
        using var json = JsonDocument.Parse(manifest);
        Assert.Equal(4, json.RootElement.GetProperty("keys").GetArrayLength());
        Assert.Equal(
            ["id", "type", "createdAt", "status", "retiredAt", "file"],
            json.RootElement.GetProperty("keys")[0].EnumerateObject().Select(item => item.Name));
        Assert.DoesNotContain("PRIVATE", manifest);

        if (!OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.GetFiles(folder.Combine("keys")))
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            }
        }

        Assert.Equal(
            store.Keys.Select(key => key.Metadata).OrderBy(key => key.Id),
            CreateStore().Keys.Select(key => key.Metadata).OrderBy(key => key.Id));
    }

    [Fact]
    public async Task Rotation_NotApplied_RestoresTheManifestAndRemovesTheNewFiles()
    {
        var store = CreateStore();
        var before = store.Keys.Select(key => key.Metadata).ToList();
        var files = KeyFiles();

        using (var rotation = await store.BeginRotationAsync(CancellationToken.None))
        {
            rotation.Save();
        }

        Assert.Equal(before, store.Keys.Select(key => key.Metadata));
        Assert.Equal(before, CreateStore().Keys.Select(key => key.Metadata));
        Assert.Equal(files, KeyFiles());

        await RotateAsync(store);
        Assert.Equal(4, store.Keys.Count);
    }

    [Fact]
    public async Task Retention_RemovesOnlyTheExpiredRetainedKeys()
    {
        var store = CreateStore();
        var oldest = store.Keys.Select(key => key.Metadata.Id).ToList();
        await RotateAsync(store);
        time.Advance(TimeSpan.FromDays(20));
        await RotateAsync(store);

        time.Advance(TimeSpan.FromDays(14.9));
        Assert.Equal(0, await store.RemoveExpiredAsync(CancellationToken.None));
        Assert.Equal(6, KeyFiles().Count);

        time.Advance(TimeSpan.FromDays(0.2));
        Assert.Equal(2, await store.RemoveExpiredAsync(CancellationToken.None));
        Assert.Equal(4, KeyFiles().Count);
        Assert.DoesNotContain(store.Keys, key => oldest.Contains(key.Metadata.Id));

        time.Advance(TimeSpan.FromDays(400));
        Assert.Equal(2, await store.RemoveExpiredAsync(CancellationToken.None));
        Assert.All(store.Keys, key => Assert.Equal(OidcKeyStatus.Active, key.Metadata.Status));
        Assert.Equal(2, CreateStore().Keys.Count);
        Assert.Contains(logs.Logs, log => log.Message == "OIDC_KEYS_REMOVED count=2");
    }

    [Fact]
    public void ExistingKeyFiles_AreImportedWithTheSameContent()
    {
        Directory.CreateDirectory(folder.Combine("old"));
        using var signing = RSA.Create(2048);
        File.WriteAllText(folder.Combine("old", "signing.pem"), signing.ExportPkcs8PrivateKeyPem());
        var settings = new OidcSettings
        {
            KeysPath = "keys",
            SigningKeyPath = "old/signing.pem",
            EncryptionKeyPath = "old/encryption.pem"
        };

        var key = CreateStore(settings).Select(OidcKeyType.Signing).Single();

        Assert.Equal(signing.ExportRSAPublicKey(), key.Key.Rsa.ExportRSAPublicKey());
        File.Delete(folder.Combine("old", "signing.pem"));
        Assert.Equal(key.Metadata.Id, CreateStore(settings).Select(OidcKeyType.Signing).Single().Metadata.Id);
    }

    [Theory]
    [InlineData("keys.json")]
    [InlineData("signing-*.pem")]
    public void MissingFiles_StopTheLoadInsteadOfCreatingNewKeys(string pattern)
    {
        _ = CreateStore().Keys;
        File.Delete(Directory.GetFiles(folder.Combine("keys"), pattern).Single());
        var files = KeyFiles();

        Assert.Throws<InvalidOperationException>(() => CreateStore().Keys);
        Assert.Equal(files, KeyFiles());
    }

    [Fact]
    public async Task Endpoints_CheckPermissionLimitAuditAndNeverReturnMaterial()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var password = TestSecrets.NewPassword();

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IIdentityService>()
                .CreateUserAsync("Member", "member@example.test", null, password, Roles.User);
        }

        var member = await LoginAsync(client, "member@example.test", password);
        var admin = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);

        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, "/api/oidc/keys"), (HttpMethod.Post, "/api/oidc/keys/rotate")
                 })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await ApiTestFactory.SendAsync(client, method, url)).StatusCode);
            Assert.Equal(
                HttpStatusCode.Forbidden, (await ApiTestFactory.SendAsync(client, method, url, token: member)).StatusCode);
        }

        using var rotated = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/oidc/keys/rotate", token: admin);
        using var limited = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/oidc/keys/rotate", token: admin);
        using var listed = await ApiTestFactory.SendAsync(client, HttpMethod.Get, "/api/oidc/keys", token: admin);

        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        var body = await ApiTestFactory.ReadAsync(listed);
        Assert.Equal(body.GetRawText(), (await ApiTestFactory.ReadAsync(rotated)).GetRawText());
        Assert.Equal(35, body.GetProperty("retentionDays").GetInt32());
        Assert.Equal(4, body.GetProperty("keys").GetArrayLength());

        foreach (var key in body.GetProperty("keys").EnumerateArray())
        {
            Assert.Equal(
                ["id", "type", "createdAt", "status", "retiredAt"], key.EnumerateObject().Select(item => item.Name));
        }

        using var check = factory.Services.CreateScope();
        var log = await check.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .SingleAsync(item => item.Action == AuditAction.OidcKeysRotated);
        Assert.True(log.Succeeded);
        Assert.Null(log.Details);
        Assert.Equal(AuditCriticality.Critical, AuditAction.OidcKeysRotated.GetCriticality());
    }

    [Fact]
    public async Task Rotate_WhenTheAuditFails_Returns503AndKeepsTheKeys()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["SeedAdmin:RequirePasswordChange"] = "false" });
        using var client = factory.CreateHttpsClient();
        var admin = await LoginAsync(client, TestSecrets.AdminEmail, factory.AdminPassword);
        var store = factory.Services.GetRequiredService<OidcKeyStore>();
        var before = store.Keys.Select(key => key.Metadata).ToList();

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database
                .ExecuteSqlRawAsync(AuditTestHost.BlockInserts);
        }

        using var response = await ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/oidc/keys/rotate", token: admin);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(before, store.Keys.Select(key => key.Metadata));
        Assert.Equal(2, Directory.GetFiles(store.Folder, "*.pem").Length);
    }

    [Fact]
    public async Task ManyRetainedKeys_TheActiveOneStillComesFirst()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        var store = factory.Services.GetRequiredService<OidcKeyStore>();

        for (var index = 0; index < 18; index++)
        {
            await RotateAsync(store);
        }

        var options = factory.Services.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;

        string ActiveId(OidcKeyType type) => store.Keys.Single(
            key => key.Metadata.Type == type && key.Metadata.Status == OidcKeyStatus.Active).Metadata.Id;

        Assert.Equal(19, options.SigningCredentials.Count);
        Assert.Equal(ActiveId(OidcKeyType.Signing), options.SigningCredentials[0].Key.KeyId);
        Assert.Equal(19, options.EncryptionCredentials.Count);
        Assert.Equal(ActiveId(OidcKeyType.Encryption), options.EncryptionCredentials[0].Key.KeyId);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(30, 1)]
    public async Task Maintenance_RotatesOnlyWhenTheIntervalIsConfiguredAndDue(int days, int expected)
    {
        using var host = new AuditTestHost(new() { ["Oidc:KeyRotationDays"] = $"{days}" });
        using var spans = new ActivityCollector();
        var store = host.Services.GetRequiredService<OidcKeyStore>();
        Assert.Equal(2, store.Keys.Count);

        async Task RunAfterAsync(int elapsedDays)
        {
            using var service = new OidcKeyMaintenanceService(
                store,
                host.Services.GetRequiredService<IServiceScopeFactory>(),
                host.Services.GetRequiredService<IOptions<OidcSettings>>(),
                new ManualTimeProvider(DateTime.UtcNow.AddDays(elapsedDays)),
                host.Services.GetRequiredService<ILogger<OidcKeyMaintenanceService>>());
            await service.RunAsync(CancellationToken.None);
        }

        await RunAfterAsync(29);
        Assert.Equal(2, store.Keys.Count);

        await RunAfterAsync(31);
        Assert.Equal(2 + (2 * expected), store.Keys.Count);

        var rotations = (await host.LogsAsync()).Where(log => log.Action == AuditAction.OidcKeysRotated).ToList();
        Assert.Equal(expected, rotations.Count);
        Assert.All(rotations, log => Assert.Null(log.ActorUserId));
        Assert.All(rotations, log => Assert.Equal("system", log.ActorEmail));
        Assert.Equal(2, spans.Spans.Count(span => span.OperationName == SpanNames.OidcKeysMaintenance
            && span.GetTagItem(IdentityHubTelemetry.ResultTag) as string == IdentityHubTelemetry.ResultOk));
    }
}
