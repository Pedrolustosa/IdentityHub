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
        EnsureKeysDirectory(keysPath);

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

        services.AddSingleton(new DataProtectionPaths(keysPath));

        return services;
    }

    public static string ResolveKeysPath(string contentRoot, string configured)
    {
        return Path.IsPathRooted(configured)
            ? Path.GetFullPath(configured)
            : Path.GetFullPath(Path.Combine(contentRoot, configured));
    }

    public static void EnsureKeysDirectory(string keysPath)
    {
        Directory.CreateDirectory(keysPath);

        if (!DirectoryProbe.CanWrite(keysPath))
        {
            throw new InvalidOperationException("DataProtection:KeysPath must be a writable directory.");
        }

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(
                    keysPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
            }
        }
    }

    public static void RestrictKeyFiles(string keysPath)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(keysPath))
        {
            try
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
            }
        }
    }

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

public sealed record DataProtectionPaths(string KeysPath);
