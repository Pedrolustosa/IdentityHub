namespace IdentityHub.Infrastructure.Settings;

public class JwtSettings
{
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public class SeedAdminSettings
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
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
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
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
