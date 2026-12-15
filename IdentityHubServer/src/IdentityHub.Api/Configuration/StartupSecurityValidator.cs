using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace IdentityHub.Api.Configuration;

public static partial class StartupSecurityValidator
{
    private const int MinKeyBytes = 32;
    private const int MinKeyDistinctCharacters = 12;
    private const int MaxAccessTokenMinutes = 1440;
    private const int MaxKeyIdLength = 50;
    private const int MaxVerifyIntervalMinutes = 43200;
    private const int MaxChainLockTimeoutSeconds = 300;
    private const int MaxSessionCacheSeconds = 60;

    private static readonly string[] PlaceholderFragments =
        ["changeme", "change-me", "secret", "example", "your-", "default", "password"];

    private static readonly string[] AnyHostValues = ["*", "0.0.0.0", "[::]"];

    private static readonly string[] RateLimitPolicies =
    [
        nameof(RateLimitingSettings.GlobalAnonymous),
        nameof(RateLimitingSettings.Register),
        nameof(RateLimitingSettings.Login),
        nameof(RateLimitingSettings.RefreshToken),
        nameof(RateLimitingSettings.ChangePassword),
        nameof(RateLimitingSettings.PasswordReset),
        nameof(RateLimitingSettings.TwoFactor),
        nameof(RateLimitingSettings.ConnectToken)
    ];

    public static async Task ValidateAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        EnsureValid(new StartupSecurityContext(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>().IsDevelopment(),
            await DatabaseInitializer.HasAdminAsync(provider.GetRequiredService<AppDbContext>()),
            provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password));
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
        ValidateAudit(context, problems);
        ValidateSessionValidation(context, problems);
        ValidateSeedAdmin(context, problems);
        ValidateAi(configuration, problems);
        ValidateRegistration(configuration, problems);
        ValidateRateLimiting(configuration, problems);
        ValidateForwardedHeaders(configuration, problems);
        ValidateIssuer(configuration, context.IsDevelopment, problems);

        if (!context.IsDevelopment)
        {
            ValidateEmail(configuration, problems);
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

        if (configuration["Audit:IntegrityKeyId"] is { } keyId
            && (string.IsNullOrWhiteSpace(keyId) || keyId.Length > MaxKeyIdLength))
        {
            problems.Add($"Audit:IntegrityKeyId must have between 1 and {MaxKeyIdLength} characters.");
        }

        ValidateRange(configuration, "Audit:VerifyIntervalMinutes", 0, MaxVerifyIntervalMinutes, problems);
        ValidateRange(configuration, "Audit:ChainLockTimeoutSeconds", 1, MaxChainLockTimeoutSeconds, problems);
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
    }

    private static void ValidateRateLimiting(IConfiguration configuration, List<string> problems)
    {
        var enabled = configuration["RateLimiting:Enabled"];

        if (!string.IsNullOrWhiteSpace(enabled) && !bool.TryParse(enabled, out _))
        {
            problems.Add("RateLimiting:Enabled must be true or false.");
        }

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

        if (IsLocal(issuer))
        {
            problems.Add("Oidc:Issuer must not point to localhost outside Development.");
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
        var hosts = (configuration["AllowedHosts"] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (hosts.Length == 0 || hosts.Any(AnyHostValues.Contains))
        {
            problems.Add("AllowedHosts must list the accepted host names outside Development.");
        }
    }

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
            || IsLocal(uri)))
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

    private static bool IsLocal(Uri uri) =>
        uri.IsLoopback || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);

    private static bool MeetsPolicy(string password, PasswordOptions policy) =>
        password.Length >= policy.RequiredLength
        && (!policy.RequireDigit || password.Any(char.IsAsciiDigit))
        && (!policy.RequireLowercase || password.Any(char.IsAsciiLetterLower))
        && (!policy.RequireUppercase || password.Any(char.IsAsciiLetterUpper))
        && (!policy.RequireNonAlphanumeric || !password.All(char.IsAsciiLetterOrDigit))
        && password.Distinct().Count() >= policy.RequiredUniqueChars;

    [GeneratedRegex(@"(.)\1{4,}|(.{2,})\2{2,}", RegexOptions.Singleline)]
    private static partial Regex RepeatedSequence();
}
