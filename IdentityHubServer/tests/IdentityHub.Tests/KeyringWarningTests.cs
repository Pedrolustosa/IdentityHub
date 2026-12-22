using System.Security.Cryptography;
using IdentityHub.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public sealed class KeyringWarningTests : IDisposable
{
    private readonly TemporaryFolder folder = new();
    private readonly CapturingLoggerProvider logs = new();
    private readonly ILoggerFactory factory;

    public KeyringWarningTests()
    {
        factory = LoggerFactory.Create(builder => builder.AddProvider(logs));
    }

    public void Dispose()
    {
        factory.Dispose();
        folder.Dispose();
    }

    private ILogger Logger => factory.CreateLogger("keyring");

    [Fact]
    public void KeyFilesThatCannotBeRestricted_WarnOnceWithoutThePath_AndEveryFileIsTried()
    {
        File.WriteAllText(folder.Combine("key-1.xml"), "<key />");
        File.WriteAllText(folder.Combine("key-2.xml"), "<key />");
        var tried = new List<string>();

        DataProtectionSetup.RestrictKeyFiles(folder.Root, Logger, (path, _) =>
        {
            tried.Add(path);
            throw new UnauthorizedAccessException($"denied {path}");
        });

        Assert.Equal(2, tried.Count);
        var entry = StableLog.Single(
            logs, LogLevel.Warning, DataProtectionSetup.PermissionsNotApplied, nameof(UnauthorizedAccessException), "denied");
        Assert.Contains("target=files", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder.Root, entry.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void KeyFilesRestricted_LogNothing()
    {
        File.WriteAllText(folder.Combine("key-1.xml"), "<key />");
        var applied = new List<UnixFileMode>();

        DataProtectionSetup.RestrictKeyFiles(folder.Root, Logger, (_, mode) => applied.Add(mode));

        Assert.Equal([UnixFileMode.UserRead | UnixFileMode.UserWrite], applied);
        Assert.Empty(logs.Logs);
    }

    [Fact]
    public void UnexpectedFailure_IsNotSwallowed()
    {
        File.WriteAllText(folder.Combine("key-1.xml"), "<key />");

        Assert.Throws<InvalidOperationException>(() =>
            DataProtectionSetup.RestrictKeyFiles(folder.Root, Logger, (_, _) => throw new InvalidOperationException()));
    }

    [Fact]
    public void DirectoryThatCannotBeRestricted_IsReportedAtStartupWithoutThePath()
    {
        var failure = DataProtectionSetup.RestrictDirectory(
            folder.Root, (path, _) => throw new IOException($"read-only {path}"));

        Assert.Equal(nameof(IOException), failure);

        DataProtectionSetup.ApplyKeyringPermissions(new DataProtectionPaths(folder.Root, failure), Logger);

        var entry = StableLog.Single(
            logs, LogLevel.Warning, DataProtectionSetup.PermissionsNotApplied, nameof(IOException), "read-only");
        Assert.Contains("target=directory", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(folder.Root, entry.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DirectoryRestricted_ReportsNoFailure()
    {
        Assert.Null(DataProtectionSetup.RestrictDirectory(folder.Root, (_, _) => { }));
        Assert.Null(DataProtectionSetup.EnsureKeysDirectory(folder.Combine("ring")));

        DataProtectionSetup.ApplyKeyringPermissions(new DataProtectionPaths(folder.Root), Logger);

        Assert.Empty(logs.Logs);
    }

    [Fact]
    public void RealPlatform_AppliesOrSkipsThePermissions_WithoutLogging()
    {
        var file = folder.Combine("key-1.xml");
        File.WriteAllText(file, "<key />");

        DataProtectionSetup.RestrictKeyFiles(folder.Root, Logger);

        Assert.Empty(logs.Logs);

        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
    }

    [Fact]
    public void NewThrottleKey_IsCreatedWithoutWarning()
    {
        var key = new LoginThrottleKey(
            new EphemeralDataProtectionProvider(), new DataProtectionPaths(folder.Root),
            factory.CreateLogger<LoginThrottleKey>());

        Assert.NotEmpty(key.Hash("value"));
        Assert.DoesNotContain(logs.Logs, log => log.Level >= LogLevel.Warning);
    }

    [Fact]
    public void UnreadableThrottleKey_IsRegeneratedWithAWarning()
    {
        var paths = new DataProtectionPaths(folder.Root);
        var original = new LoginThrottleKey(
            new EphemeralDataProtectionProvider(), paths, factory.CreateLogger<LoginThrottleKey>()).Hash("value");
        var stored = Convert.ToBase64String(File.ReadAllBytes(folder.Combine(LoginThrottleKey.FileName)));

        var regenerated = new LoginThrottleKey(
            new EphemeralDataProtectionProvider(), paths, factory.CreateLogger<LoginThrottleKey>()).Hash("value");

        Assert.NotEqual(original, regenerated);
        var entry = StableLog.Single(
            logs, LogLevel.Warning, LoginThrottleKey.Regenerated, nameof(CryptographicException), stored);
        Assert.DoesNotContain(folder.Root, entry.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(original, entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThrottleKeyWithTheWrongLength_IsRegeneratedWithAWarning()
    {
        var provider = new EphemeralDataProtectionProvider();
        File.WriteAllBytes(
            folder.Combine(LoginThrottleKey.FileName),
            provider.CreateProtector(LoginThrottleKey.Purpose).Protect(new byte[8]));

        new LoginThrottleKey(provider, new DataProtectionPaths(folder.Root), factory.CreateLogger<LoginThrottleKey>())
            .Hash("value");

        StableLog.Single(logs, LogLevel.Warning, LoginThrottleKey.Regenerated, LoginThrottleKey.InvalidLength, "value");
    }
}
