using System.Security.Cryptography.X509Certificates;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Security;

public static class DataProtectionSetup
{
    public static IServiceCollection AddPersistedDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.Configure<DataProtectionSettings>(configuration.GetSection(DataProtectionSettings.SectionName));
        var settings = configuration.GetSection(DataProtectionSettings.SectionName).Get<DataProtectionSettings>()
            ?? new DataProtectionSettings();
        var keysPath = ResolveKeysPath(environment.ContentRootPath, settings.KeysPath);
        var directoryFailure = EnsureKeysDirectory(keysPath);

        var builder = services.AddDataProtection()
            .SetApplicationName(settings.ApplicationName)
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
            .SetDefaultKeyLifetime(TimeSpan.FromDays(Math.Max(settings.KeyLifetimeDays, 1)));

        if (string.Equals(settings.ProtectionMode, DataProtectionModes.Certificate, StringComparison.OrdinalIgnoreCase))
        {
            builder.ProtectKeysWithCertificate(LoadCertificate(settings));
        }
        else if (string.Equals(settings.ProtectionMode, DataProtectionModes.Dpapi, StringComparison.OrdinalIgnoreCase)
            && OperatingSystem.IsWindows())
        {
            builder.ProtectKeysWithDpapi();
        }

        services.AddSingleton(new DataProtectionPaths(keysPath, directoryFailure));

        return services;
    }

    public static string ResolveKeysPath(string contentRoot, string configured)
    {
        return Path.IsPathRooted(configured)
            ? Path.GetFullPath(configured)
            : Path.GetFullPath(Path.Combine(contentRoot, configured));
    }

    public const string PermissionsNotApplied = "KEYRING_PERMISSIONS_NOT_APPLIED";

    public static string? EnsureKeysDirectory(string keysPath)
    {
        Directory.CreateDirectory(keysPath);

        if (!DirectoryProbe.CanWrite(keysPath))
        {
            throw new InvalidOperationException("DataProtection:KeysPath must be a writable directory.");
        }

        return OperatingSystem.IsWindows() ? null : RestrictDirectory(keysPath, SetUnixFileMode);
    }

    public static string? RestrictDirectory(string keysPath, Action<string, UnixFileMode> apply)
    {
        try
        {
            apply(keysPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return null;
        }
        catch (Exception exception) when (IsPermissionFailure(exception))
        {
            return exception.GetType().Name;
        }
    }

    public static void RestrictKeyFiles(string keysPath, ILogger logger)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        RestrictKeyFiles(keysPath, logger, SetUnixFileMode);
    }

    public static void RestrictKeyFiles(string keysPath, ILogger logger, Action<string, UnixFileMode> apply)
    {
        string? failure = null;

        foreach (var file in Directory.EnumerateFiles(keysPath))
        {
            try
            {
                apply(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (Exception exception) when (IsPermissionFailure(exception))
            {
                failure ??= exception.GetType().Name;
            }
        }

        LogPermissionsNotApplied(logger, "files", failure);
    }

    public static void ApplyKeyringPermissions(DataProtectionPaths paths, ILogger logger)
    {
        LogPermissionsNotApplied(logger, "directory", paths.DirectoryPermissionFailure);
        RestrictKeyFiles(paths.KeysPath, logger);
    }

    private static void LogPermissionsNotApplied(ILogger logger, string target, string? exceptionType)
    {
        if (exceptionType is not null)
        {
            logger.LogWarning(
                PermissionsNotApplied + " target={Target} exception={ExceptionType}", target, exceptionType);
        }
    }

    private static bool IsPermissionFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException;

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void SetUnixFileMode(string path, UnixFileMode mode) => File.SetUnixFileMode(path, mode);

    public static void LogUnprotectedKeysIfNeeded(
        IHostEnvironment environment, DataProtectionSettings settings, ILogger logger)
    {
        if (string.Equals(settings.ProtectionMode, DataProtectionModes.None, StringComparison.OrdinalIgnoreCase)
            && (!environment.IsDevelopment() || settings.AllowUnprotectedKeys))
        {
            logger.LogWarning("DATA_PROTECTION_KEYS_UNPROTECTED");
        }
    }

    private static X509Certificate2 LoadCertificate(DataProtectionSettings settings)
    {
        return X509CertificateLoader.LoadPkcs12FromFile(
            settings.CertificatePath,
            settings.CertificatePassword);
    }
}

public sealed record DataProtectionPaths(string KeysPath, string? DirectoryPermissionFailure = null);
