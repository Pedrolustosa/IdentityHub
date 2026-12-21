using System.Security.Cryptography;

namespace IdentityHub.Tests;

internal static class TestSecrets
{
    public const string AdminEmail = "root@identityhub.test";
    public const string ProductionHost = "api.identityhub.test";

    public static string NewJwtKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    public static string NewPassword() => $"Aa1{Guid.NewGuid():N}";

    public static Dictionary<string, string?> Settings(string root, string adminPassword)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = $"Data Source={Path.Combine(root, "test.db")}",
            ["Jwt:Key"] = NewJwtKey(),
            ["SeedAdmin:Email"] = AdminEmail,
            ["SeedAdmin:Password"] = adminPassword,
            ["Oidc:SigningKeyPath"] = Path.Combine(root, "keys", "signing.pem"),
            ["Oidc:EncryptionKeyPath"] = Path.Combine(root, "keys", "encryption.pem"),
            ["DataProtection:KeysPath"] = Path.Combine(root, "keys", "dataprotection"),
            ["DataProtection:ApplicationName"] = "IdentityHub.Tests",
            ["DataProtection:ProtectionMode"] = "None",
            ["Storage:AvatarsPath"] = Path.Combine(root, "avatars"),
            ["Ai:Provider"] = "Disabled",
            ["Audit:VerifyIntervalMinutes"] = "0",
            ["Auth:RefreshCookie:SameSite"] = "Strict",
            ["Auth:RefreshCookie:AllowCrossSite"] = "false"
        };

        foreach (var policy in new[]
                 {
                     "GlobalAnonymous", "Register", "Login", "RefreshToken", "ChangePassword", "PasswordReset",
                     "TwoFactor", "ConnectToken", "ConfirmEmail", "ResendConfirmation"
                 })
        {
            settings[$"RateLimiting:{policy}:PermitLimit"] = "10000";
        }

        return settings;
    }

    public static Dictionary<string, string?> ProductionSettings() => new()
    {
        ["Audit:IntegrityKey"] = NewJwtKey(),
        ["Email:Provider"] = "Smtp",
        ["Email:Host"] = "smtp.identityhub.test",
        ["Email:Port"] = "587",
        ["Email:FromAddress"] = "noreply@identityhub.test",
        ["AllowedHosts"] = ProductionHost,
        ["App:ClientBaseUrl"] = "https://app.identityhub.test",
        ["Oidc:LoginUiUrl"] = "https://app.identityhub.test",
        ["Cors:Origins:0"] = "https://app.identityhub.test",
        ["Oidc:Issuer"] = "https://id.identityhub.test",
        ["DataProtection:AllowUnprotectedKeys"] = "true"
    };
}
