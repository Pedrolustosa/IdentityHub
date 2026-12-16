namespace IdentityHub.Infrastructure.Settings;

public class DataProtectionSettings
{
    public const string SectionName = "DataProtection";

    public string KeysPath { get; set; } = "keys/dataprotection";
    public string ApplicationName { get; set; } = "IdentityHub";
    public int KeyLifetimeDays { get; set; } = 90;
    public string ProtectionMode { get; set; } = "None";
    public string CertificatePath { get; set; } = string.Empty;
    public string CertificatePassword { get; set; } = string.Empty;
    public bool AllowUnprotectedKeys { get; set; }
}

public static class DataProtectionModes
{
    public const string None = "None";
    public const string Certificate = "Certificate";
    public const string Dpapi = "Dpapi";
}
