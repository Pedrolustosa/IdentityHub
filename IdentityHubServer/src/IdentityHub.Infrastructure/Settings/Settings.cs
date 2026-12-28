namespace IdentityHub.Infrastructure.Settings;

public class KeySettings
{
    public string KeyId { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
}

public class JwtSettings
{
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string KeyId { get; set; } = "k1";
    public List<KeySettings> PreviousKeys { get; set; } = [];
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public class CleanupSettings
{
    public bool Enabled { get; set; } = true;
    public int IntervalHours { get; set; } = 24;
    public int RefreshTokenRetentionDays { get; set; } = 30;
    public int OidcRetentionDays { get; set; } = 14;
    public int BatchSize { get; set; } = 1000;
}

public class SeedAdminSettings
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool RequirePasswordChange { get; set; } = true;
}

public class RegistrationSettings
{
    public List<string> SelfAssignableRoles { get; set; } = [];
    public bool RequireEmailConfirmation { get; set; }
    public bool? PublicEnabled { get; set; }
}

public class RateLimitRule
{
    public RateLimitRule()
    {
    }

    public RateLimitRule(int permitLimit, int windowSeconds)
    {
        PermitLimit = permitLimit;
        WindowSeconds = windowSeconds;
    }

    public int PermitLimit { get; set; }
    public int WindowSeconds { get; set; }
}

public class RateLimitingSettings
{
    public bool Enabled { get; set; } = true;
    public int Ipv6PrefixLength { get; set; } = 64;
    public RateLimitRule GlobalAnonymous { get; set; } = new(300, 60);
    public RateLimitRule Register { get; set; } = new(5, 600);
    public RateLimitRule Login { get; set; } = new(10, 60);
    public RateLimitRule RefreshToken { get; set; } = new(30, 60);
    public RateLimitRule ChangePassword { get; set; } = new(5, 900);
    public RateLimitRule PasswordReset { get; set; } = new(5, 60);
    public RateLimitRule TwoFactor { get; set; } = new(5, 60);
    public RateLimitRule ConnectToken { get; set; } = new(30, 60);
    public RateLimitRule ConfirmEmail { get; set; } = new(10, 60);
    public RateLimitRule ResendConfirmation { get; set; } = new(3, 600);
}

public class SessionValidationSettings
{
    public bool Enabled { get; set; } = true;
    public int CacheSeconds { get; set; } = 15;
}

public class AuditSettings
{
    public string IntegrityKey { get; set; } = string.Empty;
    public string IntegrityKeyId { get; set; } = "k1";
    public List<KeySettings> PreviousIntegrityKeys { get; set; } = [];
    public int VerifyIntervalMinutes { get; set; } = 1440;
    public int ChainLockTimeoutSeconds { get; set; } = 10;
    public int SearchDefaultWindowDays { get; set; } = 30;
    public AuditChainSettings Chain { get; set; } = new();
}

public class AuditChainSettings
{
    public bool SealExistingOnStartup { get; set; }
}

public class AppSettings
{
    public string ClientBaseUrl { get; set; } = string.Empty;
}

public class EmailSettings
{
    public string Provider { get; set; } = "Log";
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public SmtpSettings Smtp { get; set; } = new();
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
}

public enum SmtpSecurityMode
{
    StartTls,
    SslOnConnect,
    None
}

public class SmtpSettings
{
    public SmtpSecurityMode SecurityMode { get; set; } = SmtpSecurityMode.StartTls;
}

public class AiSettings
{
    public const string AnthropicProvider = "Anthropic";

    public string Provider { get; set; } = "Disabled";
    public string Model { get; set; } = string.Empty;
    public int MaxTokens { get; set; } = 1024;
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxToolRounds { get; set; } = 5;
    public string ApiKey { get; set; } = string.Empty;
}

public class TwoFactorSettings
{
    public string Issuer { get; set; } = "IdentityHub";
}

public class StorageSettings
{
    public string AvatarsPath { get; set; } = "uploads/avatars";
    public long MaxAvatarBytes { get; set; } = 2097152;
}

public class AccessRequestSettings
{
    public int MaxPendingPerUser { get; set; } = 3;
    public int PendingExpirationHours { get; set; } = 72;
    public int SweepIntervalSeconds { get; set; } = 60;
    public bool AllowAdminRole { get; set; }
}

public class OidcSettings
{
    public string Issuer { get; set; } = "https://localhost:5001";
    public string LoginUiUrl { get; set; } = "http://localhost:4200";
    public string KeysPath { get; set; } = string.Empty;
    public string SigningKeyPath { get; set; } = "keys/oidc-signing.pem";
    public string EncryptionKeyPath { get; set; } = "keys/oidc-encryption.pem";
    public int AuthorizationCodeLifetimeMinutes { get; set; } = 5;
    public int AccessTokenLifetimeMinutes { get; set; } = 15;
    public int IdTokenLifetimeMinutes { get; set; } = 15;
    public int RefreshTokenLifetimeDays { get; set; } = 14;
    public string IdpCookieSameSite { get; set; } = "Lax";
    public int IdpSessionHours { get; set; } = 8;
    public int RetiredKeyRetentionDays { get; set; } = 35;
    public int KeyRotationDays { get; set; }
}

public class BackupSettings
{
    public bool Enabled { get; set; }
    public string Path { get; set; } = string.Empty;
    public int IntervalHours { get; set; } = 24;
    public int Retain { get; set; } = 7;
}
