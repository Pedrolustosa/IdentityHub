using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using IdentityHub.Api.Extensions;
using IdentityHub.Api.Observability;
using IdentityHub.Api.Security;
using IdentityHub.Application.Options;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using IdentityHub.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace IdentityHub.Api.Configuration;

public static partial class StartupSecurityValidator
{
    public const string SealExistingOnStartupKey = "Audit:Chain:SealExistingOnStartup";
    public const string SmtpSecurityModeKey = "Email:Smtp:SecurityMode";

    private const int MinKeyBytes = 32;
    private const int MinKeyDistinctCharacters = 12;
    private const int MaxAccessTokenMinutes = 1440;
    private const int MaxVerifyIntervalMinutes = 43200;
    private const int MaxChainLockTimeoutSeconds = 300;
    private const int MaxSearchDefaultWindowDays = 365;
    private const int MaxSessionCacheSeconds = 60;
    private const int MaxKeyRetentionDays = 3650;
    private const int KeyRetentionMarginDays = 1;
    private const int MaxBackupIntervalHours = 720;
    private const int MaxBackups = 1000;
    private const int MaxRefreshTokenReuseGraceSeconds = 60;
    private const int MaxCleanupIntervalHours = 720;
    private const int MaxCleanupRetentionDays = 3650;
    private const int MaxCleanupBatchSize = 100_000;

    private static readonly string[] PlaceholderFragments =
        ["changeme", "change-me", "secret", "example", "your-", "default", "password"];

    private static readonly string[] RateLimitPolicies =
    [
        nameof(RateLimitingSettings.GlobalAnonymous),
        nameof(RateLimitingSettings.Register),
        nameof(RateLimitingSettings.Login),
        nameof(RateLimitingSettings.RefreshToken),
        nameof(RateLimitingSettings.ChangePassword),
        nameof(RateLimitingSettings.PasswordReset),
        nameof(RateLimitingSettings.TwoFactor),
        nameof(RateLimitingSettings.ConnectToken),
        nameof(RateLimitingSettings.ConfirmEmail),
        nameof(RateLimitingSettings.ResendConfirmation)
    ];

    public static async Task ValidateAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        EnsureValid(new StartupSecurityContext(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>().IsDevelopment(),
            await DatabaseInitializer.HasAdminAsync(provider.GetRequiredService<AppDbContext>()),
            provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password)
        {
            ContentRootPath = provider.GetRequiredService<IHostEnvironment>().ContentRootPath
        });
    }

    public static void EnsureValid(StartupSecurityContext context)
    {
        var problems = Validate(context);

        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"The application cannot start because of invalid configuration ({problems.Count}):"
                + string.Concat(problems.Select(problem => $"{Environment.NewLine}- {problem}")));
        }
    }

    public static IReadOnlyList<string> Validate(StartupSecurityContext context)
    {
        var problems = new List<string>();
        var configuration = context.Configuration;

        ValidateJwt(context, problems);
        ValidateAuth(configuration, problems);
        ValidateCleanup(context, problems);
        ValidateAudit(context, problems);
        ValidateSessionValidation(context, problems);
        ValidateSeedAdmin(context, problems);
        ValidateAi(configuration, problems);
        ValidateRegistration(configuration, problems);
        ValidateRateLimiting(configuration, context.IsDevelopment, problems);
        ValidateSmtpSecurity(configuration, context.IsDevelopment, problems);
        ValidateForwardedHeaders(configuration, problems);
        ValidateIssuer(configuration, context.IsDevelopment, problems);
        ValidateOidcKeys(configuration, problems);
        ValidateDataProtection(context, problems);
        ValidateBackup(context, problems);
        ValidateTelemetry(configuration, context.IsDevelopment, problems);
        ValidateRefreshCookie(configuration, context.IsDevelopment, problems);
        ValidateLoginThrottle(configuration, problems);

        if (!context.IsDevelopment)
        {
            ValidateEmail(configuration, problems);
            ValidatePublicUrl(configuration, "App:ClientBaseUrl", problems);
            ValidatePublicUrl(configuration, "Oidc:LoginUiUrl", problems);
            ValidateAllowedHosts(configuration, problems);
            ValidateCors(configuration, problems);
        }

        return problems;
    }

    private static void ValidateJwt(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;
        var key = configuration["Jwt:Key"];

        if (string.IsNullOrWhiteSpace(key))
        {
            problems.Add("Jwt:Key is required. Set it with user-secrets or the Jwt__Key environment variable.");
        }
        else
        {
            ValidateKeyStrength(context, "Jwt:Key", key, problems);
        }

        ValidateKeyId(configuration, "Jwt:KeyId", JwtKeyId(), problems);
        ValidatePreviousKeys(
            context, "Jwt:PreviousKeys", key, configuration["Jwt:KeyId"] ?? new JwtSettings().KeyId, JwtKeyId(), problems);

        Require(configuration, "Jwt:Issuer", problems);
        Require(configuration, "Jwt:Audience", problems);

        if (!int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var minutes)
            || minutes is < 1 or > MaxAccessTokenMinutes)
        {
            problems.Add($"Jwt:AccessTokenMinutes is required and must be between 1 and {MaxAccessTokenMinutes}.");
        }
    }

    private static void ValidateKeyStrength(
        StartupSecurityContext context, string name, string key, List<string> problems)
    {
        if (Encoding.UTF8.GetByteCount(key) < MinKeyBytes)
        {
            problems.Add($"{name} must have at least {MinKeyBytes} bytes.");
        }

        if (key.Distinct().Count() < MinKeyDistinctCharacters)
        {
            problems.Add($"{name} must have at least {MinKeyDistinctCharacters} distinct characters.");
        }

        if (PlaceholderFragments.Any(fragment => key.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            || RepeatedSequence().IsMatch(key))
        {
            problems.Add($"{name} must not contain placeholder text or repeated sequences.");
        }

        if (context.IsForbidden(key))
        {
            problems.Add($"{name} uses a value that was published in the repository. Generate a new one.");
        }
    }

    private static void ValidateKeyId(
        IConfiguration configuration, string name, Regex format, List<string> problems)
    {
        if (configuration[name] is { } keyId && !format.IsMatch(keyId))
        {
            problems.Add($"{name} has an invalid format or length.");
        }
    }

    private static void ValidatePreviousKeys(
        StartupSecurityContext context, string section, string? activeKey, string activeKeyId, Regex format,
        List<string> problems)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal) { activeKey ?? string.Empty };
        var keyIds = new HashSet<string>(StringComparer.Ordinal) { activeKeyId };

        foreach (var item in context.Configuration.GetSection(section).GetChildren())
        {
            var name = $"{section}:{item.Key}";
            var key = item["Key"];
            var keyId = item["KeyId"];

            if (string.IsNullOrWhiteSpace(key))
            {
                problems.Add($"{name}:Key is required.");
            }
            else
            {
                ValidateKeyStrength(context, $"{name}:Key", key, problems);

                if (!keys.Add(key))
                {
                    problems.Add($"{name}:Key must be different from the active key and from the other previous keys.");
                }
            }

            if (keyId is null || !format.IsMatch(keyId))
            {
                problems.Add($"{name}:KeyId is required and must have a valid format and length.");
            }
            else if (!keyIds.Add(keyId))
            {
                problems.Add($"{name}:KeyId must be unique.");
            }
        }
    }

    private static void ValidateOidcKeys(IConfiguration configuration, List<string> problems)
    {
        var defaults = new OidcSettings();
        var longestMinutes = new[]
        {
            configuration.GetValue("Oidc:AuthorizationCodeLifetimeMinutes", defaults.AuthorizationCodeLifetimeMinutes),
            configuration.GetValue("Oidc:AccessTokenLifetimeMinutes", defaults.AccessTokenLifetimeMinutes),
            configuration.GetValue("Oidc:IdTokenLifetimeMinutes", defaults.IdTokenLifetimeMinutes)
        }.Max();
        var longestDays = Math.Max(
            TimeSpan.FromMinutes(longestMinutes).TotalDays,
            configuration.GetValue("Oidc:RefreshTokenLifetimeDays", defaults.RefreshTokenLifetimeDays));
        var minimum = (int)Math.Ceiling(longestDays) + KeyRetentionMarginDays;

        if (!int.TryParse(configuration["Oidc:RetiredKeyRetentionDays"] ?? $"{defaults.RetiredKeyRetentionDays}", out var days)
            || days < minimum
            || days > MaxKeyRetentionDays)
        {
            problems.Add(
                $"Oidc:RetiredKeyRetentionDays must be between {minimum} (the longest token lifetime plus "
                + $"{KeyRetentionMarginDays} day) and {MaxKeyRetentionDays}.");
        }

        ValidateRange(configuration, "Oidc:KeyRotationDays", 0, MaxKeyRetentionDays, problems);
    }

    private static void ValidateDataProtection(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;
        var defaults = new DataProtectionSettings();
        var applicationName = configuration["DataProtection:ApplicationName"] ?? defaults.ApplicationName;
        var keysPath = configuration["DataProtection:KeysPath"] ?? defaults.KeysPath;
        var mode = configuration["DataProtection:ProtectionMode"] ?? defaults.ProtectionMode;

        if (string.IsNullOrWhiteSpace(applicationName))
        {
            problems.Add("DataProtection:ApplicationName is required.");
        }

        if (string.IsNullOrWhiteSpace(keysPath))
        {
            problems.Add("DataProtection:KeysPath is required.");
        }

        ValidateRange(configuration, "DataProtection:KeyLifetimeDays", 1, MaxKeyRetentionDays, problems);

        if (!string.Equals(mode, DataProtectionModes.None, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mode, DataProtectionModes.Certificate, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mode, DataProtectionModes.Dpapi, StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("DataProtection:ProtectionMode must be None, Certificate or Dpapi.");
        }

        if (string.Equals(mode, DataProtectionModes.None, StringComparison.OrdinalIgnoreCase) && !context.IsDevelopment)
        {
            var allow = configuration["DataProtection:AllowUnprotectedKeys"];

            if (!bool.TryParse(allow, out var allowed) || !allowed)
            {
                problems.Add(
                    "DataProtection:ProtectionMode cannot be None outside Development unless DataProtection:AllowUnprotectedKeys is true.");
            }
        }

        if (string.Equals(mode, DataProtectionModes.Dpapi, StringComparison.OrdinalIgnoreCase)
            && !OperatingSystem.IsWindows())
        {
            problems.Add("DataProtection:ProtectionMode Dpapi is only supported on Windows.");
        }

        if (!string.Equals(mode, DataProtectionModes.Certificate, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(configuration["DataProtection:CertificatePath"]))
        {
            problems.Add("DataProtection:CertificatePath is required when DataProtection:ProtectionMode is Certificate.");
        }

        if (string.IsNullOrWhiteSpace(configuration["DataProtection:CertificatePassword"]))
        {
            problems.Add("DataProtection:CertificatePassword is required when DataProtection:ProtectionMode is Certificate.");
        }

        if (string.IsNullOrWhiteSpace(configuration["DataProtection:CertificatePath"])
            || string.IsNullOrWhiteSpace(configuration["DataProtection:CertificatePassword"]))
        {
            return;
        }

        try
        {
            using var certificate = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(
                configuration["DataProtection:CertificatePath"]!,
                configuration["DataProtection:CertificatePassword"]);
        }
        catch (Exception)
        {
            problems.Add("DataProtection:CertificatePath could not be loaded with DataProtection:CertificatePassword.");
        }
    }

    private static void ValidateBackup(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;

        ValidateRange(configuration, "Backup:IntervalHours", 1, MaxBackupIntervalHours, problems);
        ValidateRange(configuration, "Backup:Retain", 1, MaxBackups, problems);

        if (configuration["Backup:Enabled"] is not { } value)
        {
            return;
        }

        if (!bool.TryParse(value, out var enabled))
        {
            problems.Add("Backup:Enabled must be true or false.");
        }
        else if (enabled && string.IsNullOrWhiteSpace(configuration["Backup:Path"]))
        {
            problems.Add("Backup:Path is required when Backup:Enabled is true.");
        }
        else if (enabled
            && !DirectoryProbe.IsWritable(Path.Combine(context.ContentRootPath, configuration["Backup:Path"]!)))
        {
            problems.Add("Backup:Path must be a writable directory when Backup:Enabled is true.");
        }
    }

    private static void ValidateTelemetry(IConfiguration configuration, bool isDevelopment, List<string> problems)
    {
        var settings = TelemetrySettings.Read(configuration, problems);

        if (settings.Enabled && !isDevelopment && settings.UsesInsecureRemoteEndpoint && !settings.AllowInsecureEndpoint)
        {
            problems.Add(
                "Telemetry:Otlp:Endpoint must use https outside Development unless it is a local host "
                + "or Telemetry:Otlp:AllowInsecureEndpoint is true.");
        }
    }

    private static void ValidateAuth(IConfiguration configuration, List<string> problems)
    {
        ValidateRange(
            configuration,
            "Auth:RefreshTokenReuseGraceSeconds",
            0,
            MaxRefreshTokenReuseGraceSeconds,
            problems);
    }

    private static void ValidateCleanup(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;

        if (configuration["Cleanup:Enabled"] is { } enabledValue)
        {
            if (!bool.TryParse(enabledValue, out var enabled))
            {
                problems.Add("Cleanup:Enabled must be true or false.");
            }
            else if (!enabled && !context.IsDevelopment)
            {
                problems.Add("Cleanup:Enabled can be false only in Development.");
            }
        }

        ValidateRange(configuration, "Cleanup:IntervalHours", 1, MaxCleanupIntervalHours, problems);
        ValidateRange(configuration, "Cleanup:RefreshTokenRetentionDays", 1, MaxCleanupRetentionDays, problems);
        ValidateRange(configuration, "Cleanup:OidcRetentionDays", 1, MaxCleanupRetentionDays, problems);
        ValidateRange(configuration, "Cleanup:BatchSize", 1, MaxCleanupBatchSize, problems);
    }

    private static void ValidateAudit(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;
        var key = configuration["Audit:IntegrityKey"];

        if (!string.IsNullOrWhiteSpace(key))
        {
            ValidateKeyStrength(context, "Audit:IntegrityKey", key, problems);
        }
        else if (!context.IsDevelopment)
        {
            problems.Add(
                "Audit:IntegrityKey is required outside Development. "
                + "Set it with user-secrets or the Audit__IntegrityKey environment variable.");
        }

        ValidateKeyId(configuration, "Audit:IntegrityKeyId", AuditKeyId(), problems);
        ValidatePreviousKeys(
            context, "Audit:PreviousIntegrityKeys", key,
            configuration["Audit:IntegrityKeyId"] ?? new AuditSettings().IntegrityKeyId, AuditKeyId(), problems);

        ValidateRange(configuration, "Audit:VerifyIntervalMinutes", 0, MaxVerifyIntervalMinutes, problems);
        ValidateRange(configuration, "Audit:ChainLockTimeoutSeconds", 1, MaxChainLockTimeoutSeconds, problems);
        ValidateRange(configuration, "Audit:SearchDefaultWindowDays", 1, MaxSearchDefaultWindowDays, problems);

        if (configuration[SealExistingOnStartupKey] is { } seal && !bool.TryParse(seal, out _))
        {
            problems.Add($"{SealExistingOnStartupKey} must be true or false.");
        }
    }

    private static void ValidateSessionValidation(StartupSecurityContext context, List<string> problems)
    {
        ValidateRange(context.Configuration, "SessionValidation:CacheSeconds", 0, MaxSessionCacheSeconds, problems);

        if (context.Configuration["SessionValidation:Enabled"] is not { } value)
        {
            return;
        }

        if (!bool.TryParse(value, out var enabled))
        {
            problems.Add("SessionValidation:Enabled must be true or false.");
        }
        else if (!enabled && !context.IsDevelopment)
        {
            problems.Add("SessionValidation:Enabled can be false only in Development.");
        }
    }

    private static void ValidateRange(
        IConfiguration configuration, string key, int min, int max, List<string> problems)
    {
        if (configuration[key] is { } value && (!int.TryParse(value, out var number) || number < min || number > max))
        {
            problems.Add($"{key} must be a whole number between {min} and {max}.");
        }
    }

    private static void ValidateSeedAdmin(StartupSecurityContext context, List<string> problems)
    {
        var configuration = context.Configuration;
        var requireChange = configuration["SeedAdmin:RequirePasswordChange"];

        if (!string.IsNullOrWhiteSpace(requireChange))
        {
            if (!bool.TryParse(requireChange, out var required))
            {
                problems.Add("SeedAdmin:RequirePasswordChange must be true or false.");
            }
            else if (!required && !context.IsDevelopment)
            {
                problems.Add("SeedAdmin:RequirePasswordChange can be false only in Development.");
            }
        }

        if (context.AdminExists)
        {
            return;
        }

        var email = configuration["SeedAdmin:Email"];

        if (string.IsNullOrWhiteSpace(email))
        {
            problems.Add("SeedAdmin:Email is required while the database has no Admin user.");
        }
        else
        {
            if (!IsEmail(email))
            {
                problems.Add("SeedAdmin:Email must be a valid email address.");
            }

            if (context.IsForbidden(email))
            {
                problems.Add("SeedAdmin:Email uses a value that was published in the repository. Choose another one.");
            }
        }

        var password = configuration["SeedAdmin:Password"];

        if (string.IsNullOrWhiteSpace(password))
        {
            problems.Add("SeedAdmin:Password is required while the database has no Admin user.");
            return;
        }

        if (!MeetsPolicy(password, context.PasswordPolicy))
        {
            problems.Add("SeedAdmin:Password does not meet the password policy.");
        }

        if (context.IsForbidden(password))
        {
            problems.Add("SeedAdmin:Password uses a value that was published in the repository. Choose a new one.");
        }
    }

    private static void ValidateAi(IConfiguration configuration, List<string> problems)
    {
        var provider = configuration["Ai:Provider"];

        if (!string.IsNullOrWhiteSpace(provider)
            && !string.Equals(provider, "Disabled", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(configuration["Ai:ApiKey"]))
        {
            problems.Add("Ai:ApiKey is required when Ai:Provider is not Disabled.");
        }
    }

    private static void ValidateRegistration(IConfiguration configuration, List<string> problems)
    {
        if (ReadList(configuration, "Registration:SelfAssignableRoles")
            .Any(role => string.Equals(role.Trim(), Roles.Admin, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add("Registration:SelfAssignableRoles must not include the Admin role.");
        }

        if (configuration["Registration:RequireEmailConfirmation"] is { } value && !bool.TryParse(value, out _))
        {
            problems.Add("Registration:RequireEmailConfirmation must be true or false.");
        }
    }

    private static void ValidateRateLimiting(IConfiguration configuration, bool isDevelopment, List<string> problems)
    {
        var enabled = configuration["RateLimiting:Enabled"];

        if (!string.IsNullOrWhiteSpace(enabled))
        {
            if (!bool.TryParse(enabled, out var isEnabled))
            {
                problems.Add("RateLimiting:Enabled must be true or false.");
            }
            else if (!isEnabled && !isDevelopment)
            {
                problems.Add("RateLimiting:Enabled can be false only in Development.");
            }
        }

        ValidateRange(
            configuration,
            "RateLimiting:Ipv6PrefixLength",
            ClientPartitionKey.MinIpv6PrefixLength,
            ClientPartitionKey.MaxIpv6PrefixLength,
            problems);

        foreach (var policy in RateLimitPolicies)
        {
            foreach (var name in new[] { nameof(RateLimitRule.PermitLimit), nameof(RateLimitRule.WindowSeconds) })
            {
                var key = $"RateLimiting:{policy}:{name}";

                if (configuration[key] is { } value && (!int.TryParse(value, out var number) || number < 1))
                {
                    problems.Add($"{key} must be a whole number greater than zero.");
                }
            }
        }
    }

    private static void ValidateForwardedHeaders(IConfiguration configuration, List<string> problems)
    {
        if (ReadList(configuration, "ForwardedHeaders:KnownProxies").Any(proxy => !IPAddress.TryParse(proxy, out _)))
        {
            problems.Add("ForwardedHeaders:KnownProxies must contain only IP addresses.");
        }

        if (ReadList(configuration, "ForwardedHeaders:KnownNetworks").Any(network => !IPNetwork.TryParse(network, out _)))
        {
            problems.Add("ForwardedHeaders:KnownNetworks must contain only networks in CIDR notation.");
        }
    }

    private static void ValidateIssuer(IConfiguration configuration, bool isDevelopment, List<string> problems)
    {
        if (!Uri.TryCreate(configuration["Oidc:Issuer"], UriKind.Absolute, out var issuer))
        {
            problems.Add("Oidc:Issuer is required and must be an absolute URL.");
            return;
        }

        if (isDevelopment)
        {
            return;
        }

        if (issuer.Scheme != Uri.UriSchemeHttps)
        {
            problems.Add("Oidc:Issuer must use https outside Development.");
        }

        if (LocalHost.IsLocal(issuer))
        {
            problems.Add("Oidc:Issuer must not point to localhost outside Development.");
        }
    }

    private static void ValidateSmtpSecurity(IConfiguration configuration, bool isDevelopment, List<string> problems)
    {
        if (configuration[SmtpSecurityModeKey] is not { } value)
        {
            return;
        }

        if (!TryParseSmtpSecurityMode(value, out var mode))
        {
            problems.Add($"{SmtpSecurityModeKey} must be StartTls, SslOnConnect or None.");
        }
        else if (mode == SmtpSecurityMode.None && !isDevelopment)
        {
            problems.Add($"{SmtpSecurityModeKey} cannot be None outside Development.");
        }
    }

    public static bool TryParseSmtpSecurityMode(string? value, out SmtpSecurityMode mode)
    {
        mode = new SmtpSettings().SecurityMode;

        if (value is null)
        {
            return true;
        }

        var name = Enum.GetNames<SmtpSecurityMode>()
            .FirstOrDefault(item => string.Equals(item, value.Trim(), StringComparison.OrdinalIgnoreCase));

        return name is not null && Enum.TryParse(name, out mode);
    }

    private static void ValidatePublicUrl(IConfiguration configuration, string key, List<string> problems)
    {
        if (!Uri.TryCreate(configuration[key], UriKind.Absolute, out var uri))
        {
            problems.Add($"{key} is required and must be an absolute URL outside Development.");
            return;
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            problems.Add($"{key} must use https outside Development.");
        }

        if (LocalHost.IsLocal(uri))
        {
            problems.Add($"{key} must not point to a local host outside Development.");
        }
    }

    private static void ValidateEmail(IConfiguration configuration, List<string> problems)
    {
        if (!string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("Email:Provider must be Smtp outside Development.");
        }

        Require(configuration, "Email:Host", problems);

        if (!int.TryParse(configuration["Email:Port"], out var port) || port is < 1 or > 65535)
        {
            problems.Add("Email:Port is required and must be between 1 and 65535.");
        }

        if (!IsEmail(configuration["Email:FromAddress"]))
        {
            problems.Add("Email:FromAddress is required and must be a valid email address.");
        }
    }

    private static void ValidateAllowedHosts(IConfiguration configuration, List<string> problems)
    {
        var entries = (configuration["AllowedHosts"] ?? string.Empty).Split(';', StringSplitOptions.TrimEntries);

        if (entries.All(string.IsNullOrEmpty))
        {
            problems.Add("AllowedHosts must list the accepted host names outside Development.");
            return;
        }

        if (entries.Any(string.IsNullOrEmpty))
        {
            problems.Add("AllowedHosts must not contain empty entries outside Development.");
        }

        var named = entries.Where(entry => entry.Length > 0).ToList();

        if (named.Any(entry => !IsAllowedWildcard(entry)))
        {
            problems.Add(
                "AllowedHosts must not contain wildcards outside Development, except a leading subdomain wildcard (*.).");
        }

        if (named.Any(entry => LocalHost.IsLocal(HostOf(entry))))
        {
            problems.Add("AllowedHosts must not contain local hosts outside Development.");
        }
    }

    private static bool IsAllowedWildcard(string entry)
    {
        var host = entry.StartsWith("*.", StringComparison.Ordinal) ? entry[2..] : entry;

        return !host.Contains('*') && host.Trim('.').Length > 0;
    }

    private static string HostOf(string entry)
    {
        var host = new HostString(entry).Host;

        return host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;
    }

    private static void ValidateLoginThrottle(IConfiguration configuration, List<string> problems)
    {
        var section = LoginThrottleOptions.SectionName;
        LoginThrottleOptions? options;

        try
        {
            options = configuration.GetSection(section).Get<LoginThrottleOptions>();
        }
        catch (InvalidOperationException)
        {
            problems.Add($"{section} has a value that is not a number or a time span.");
            return;
        }

        options ??= new LoginThrottleOptions();

        if (options.MaxFailures <= 0)
        {
            problems.Add($"{section}:MaxFailures must be greater than zero.");
        }

        if (options.Window <= TimeSpan.Zero)
        {
            problems.Add($"{section}:Window must be greater than zero.");
        }

        if (options.ResetAfter <= TimeSpan.Zero)
        {
            problems.Add($"{section}:ResetAfter must be greater than zero.");
        }

        if (options.UnknownAccountAuditLimit is <= 0 or > LoginThrottleOptions.MaxUnknownAccountAuditLimit)
        {
            problems.Add(
                $"{section}:UnknownAccountAuditLimit must be between 1 and {LoginThrottleOptions.MaxUnknownAccountAuditLimit}.");
        }

        if (options.MaxEntries is < LoginThrottleOptions.MinEntries or > LoginThrottleOptions.MaxEntriesLimit)
        {
            problems.Add(
                $"{section}:MaxEntries must be between {LoginThrottleOptions.MinEntries} and {LoginThrottleOptions.MaxEntriesLimit}.");
        }

        var durations = options.ResolvedLockDurations;

        if (durations.Any(duration => duration <= TimeSpan.Zero)
            || durations.Zip(durations.Skip(1)).Any(pair => pair.Second <= pair.First))
        {
            problems.Add($"{section}:LockDurations must be positive and increasing.");
        }
    }

    private static void ValidateRefreshCookie(IConfiguration configuration, bool isDevelopment, List<string> problems)
    {
        var section = RefreshCookieOptions.SectionName;
        var sameSite = SameSiteMode.Strict;
        var secure = RefreshCookieSecurePolicy.Always;
        var allowCrossSite = false;

        if (configuration[$"{section}:SameSite"] is { Length: > 0 } rawSameSite
            && (!Enum.TryParse(rawSameSite, true, out sameSite)
                || !Enum.IsDefined(sameSite)
                || sameSite == SameSiteMode.Unspecified))
        {
            problems.Add($"{section}:SameSite must be Strict, Lax or None.");
            return;
        }

        if (configuration[$"{section}:Secure"] is { Length: > 0 } rawSecure
            && (!Enum.TryParse(rawSecure, true, out secure) || !Enum.IsDefined(secure)))
        {
            problems.Add($"{section}:Secure must be Always or SameAsRequest.");
            return;
        }

        if (configuration[$"{section}:AllowCrossSite"] is { Length: > 0 } rawCrossSite
            && !bool.TryParse(rawCrossSite, out allowCrossSite))
        {
            problems.Add($"{section}:AllowCrossSite must be true or false.");
            return;
        }

        var name = configuration[$"{section}:Name"];

        if (!string.IsNullOrEmpty(name) && !CookieName().IsMatch(name))
        {
            problems.Add($"{section}:Name must be a valid cookie name.");
        }

        if (configuration[$"{section}:Path"] is { Length: > 0 } path && !path.StartsWith('/'))
        {
            problems.Add($"{section}:Path must start with '/'.");
        }

        if (isDevelopment)
        {
            return;
        }

        if (secure != RefreshCookieSecurePolicy.Always)
        {
            problems.Add($"{section}:Secure must be Always outside Development.");
        }

        if (sameSite == SameSiteMode.None && !allowCrossSite)
        {
            problems.Add($"{section}:SameSite=None requires {section}:AllowCrossSite=true outside Development.");
        }

        if (sameSite == SameSiteMode.None && ReadList(configuration, "Cors:Origins").Any(origin =>
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        {
            problems.Add($"{section}:SameSite=None requires every Cors:Origins entry to be https.");
        }

        if (secure == RefreshCookieSecurePolicy.Always
            && !string.IsNullOrEmpty(name)
            && !name.StartsWith(RefreshCookieOptions.SecurePrefix, StringComparison.Ordinal))
        {
            problems.Add($"{section}:Name must start with {RefreshCookieOptions.SecurePrefix} when the cookie is always Secure.");
        }
    }

    public static bool AllowsCrossSiteRefreshCookie(IConfiguration configuration) =>
        Enum.TryParse<SameSiteMode>(configuration[$"{RefreshCookieOptions.SectionName}:SameSite"], true, out var sameSite)
        && sameSite == SameSiteMode.None
        && configuration.GetValue($"{RefreshCookieOptions.SectionName}:AllowCrossSite", false);

    private static void ValidateCors(IConfiguration configuration, List<string> problems)
    {
        var origins = ReadList(configuration, "Cors:Origins");

        if (origins.Count == 0)
        {
            problems.Add("Cors:Origins must have at least one origin outside Development.");
            return;
        }

        if (origins.Any(origin => origin.Contains('*')
            || !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || LocalHost.IsLocal(uri)))
        {
            problems.Add("Cors:Origins must contain only https origins, without wildcards or localhost, outside Development.");
        }
    }

    private static void Require(IConfiguration configuration, string key, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(configuration[key]))
        {
            problems.Add($"{key} is required.");
        }
    }

    private static List<string> ReadList(IConfiguration configuration, string key) =>
        configuration.GetSection(key).GetChildren()
            .Select(item => item.Value)
            .OfType<string>()
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();

    private static bool IsEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) && MailAddress.TryCreate(value, out var address) && address.Address == value;

    private static bool MeetsPolicy(string password, PasswordOptions policy) =>
        password.Length >= policy.RequiredLength
        && (!policy.RequireDigit || password.Any(char.IsAsciiDigit))
        && (!policy.RequireLowercase || password.Any(char.IsAsciiLetterLower))
        && (!policy.RequireUppercase || password.Any(char.IsAsciiLetterUpper))
        && (!policy.RequireNonAlphanumeric || !password.All(char.IsAsciiLetterOrDigit))
        && password.Distinct().Count() >= policy.RequiredUniqueChars;

    [GeneratedRegex(@"(.)\1{4,}|(.{2,})\2{2,}", RegexOptions.Singleline)]
    private static partial Regex RepeatedSequence();

    [GeneratedRegex(@"^[A-Za-z0-9!#$%&'*+.^_`|~-]+$")]
    private static partial Regex CookieName();

    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,32}\z")]
    private static partial Regex JwtKeyId();

    [GeneratedRegex(@"^(?=.*\S)[^\r\n]{1,50}\z")]
    private static partial Regex AuditKeyId();
}
