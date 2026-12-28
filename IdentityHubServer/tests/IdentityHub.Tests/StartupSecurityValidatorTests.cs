using System.Security.Cryptography;
using System.Text;
using IdentityHub.Api.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;

namespace IdentityHub.Tests;

public class StartupSecurityValidatorTests
{
    private static readonly PasswordOptions Policy = new() { RequiredLength = 8, RequireNonAlphanumeric = false };

    private static Dictionary<string, string?> Valid(bool production = false)
    {
        var settings = TestSecrets.Settings("root", TestSecrets.NewPassword());
        settings["Jwt:Issuer"] = "IdentityHub";
        settings["Jwt:Audience"] = "IdentityHub.Client";
        settings["Jwt:AccessTokenMinutes"] = "15";
        settings["Oidc:Issuer"] = "https://localhost:5001";

        if (production)
        {
            foreach (var (key, value) in TestSecrets.ProductionSettings())
            {
                settings[key] = value;
            }
        }

        return settings;
    }

    private static StartupSecurityContext Context(
        Dictionary<string, string?> settings, bool production = false, bool adminExists = false,
        IReadOnlySet<string>? forbidden = null) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), !production, adminExists, Policy, forbidden);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidConfiguration_HasNoProblems(bool production)
    {
        Assert.Empty(StartupSecurityValidator.Validate(Context(Valid(production), production)));
    }

    [Theory]
    [InlineData("UnknownAccountAuditLimit", "0", false)]
    [InlineData("UnknownAccountAuditLimit", "-1", true)]
    [InlineData("UnknownAccountAuditLimit", "1001", false)]
    [InlineData("MaxEntries", "999", true)]
    [InlineData("MaxEntries", "0", false)]
    [InlineData("MaxEntries", "10000001", true)]
    public void LoginThrottleLimits_OutsideTheirRange_AreRejected(string option, string value, bool production)
    {
        var settings = Valid(production);
        settings[$"Auth:LoginThrottle:{option}"] = value;

        var problem = Assert.Single(StartupSecurityValidator.Validate(Context(settings, production)));

        Assert.StartsWith($"Auth:LoginThrottle:{option} must be between", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("UnknownAccountAuditLimit", "1")]
    [InlineData("UnknownAccountAuditLimit", "1000")]
    [InlineData("MaxEntries", "1000")]
    [InlineData("MaxEntries", "10000000")]
    public void LoginThrottleLimits_AtTheEdgesOfTheirRange_AreAccepted(string option, string value)
    {
        var settings = Valid();
        settings[$"Auth:LoginThrottle:{option}"] = value;

        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData(null, "required")]
    [InlineData("", "required")]
    [InlineData("k3J9xQ7mZ2pL5vB8", "32 bytes")]
    [InlineData("abcdeabcdeabcdeabcdeabcdeabcdeabcde", "distinct")]
    [InlineData("k3J9xQ7mZ2pL5vB8-changeme-tR4wY6nH1sD0", "placeholder")]
    [InlineData("k3J9xQ7mZ2pL5vB8-My-Secret-tR4wY6nH1sD0", "placeholder")]
    [InlineData("k3J9xQ7mZ2pL5vB8tR4wY6nH1sD0aaaaaaaa", "repeated")]
    public void JwtKey_WhenWeak_IsRejectedWithoutTheValue(string? key, string rule)
    {
        var settings = Valid();
        settings["Jwt:Key"] = key;

        var problems = StartupSecurityValidator.Validate(Context(settings));

        Assert.Contains(problems, problem => problem.StartsWith("Jwt:Key") && problem.Contains(rule));
        Assert.All(problems, problem => Assert.True(string.IsNullOrEmpty(key) || !problem.Contains(key)));
    }

    [Fact]
    public void PublishedValues_AreRejectedByHash()
    {
        var settings = Valid();
        var forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Hash(settings["Jwt:Key"]!), Hash(settings["SeedAdmin:Email"]!), Hash(settings["SeedAdmin:Password"]!)
        };

        var problems = StartupSecurityValidator.Validate(Context(settings, forbidden: forbidden));

        Assert.Equal(3, problems.Count);
        Assert.All(problems, problem => Assert.Contains("published in the repository", problem));
    }

    [Fact]
    public void EveryProblem_IsListedInOneExceptionWithoutValues()
    {
        var settings = Valid();
        settings["Jwt:Key"] = "short-key-value";
        settings["Jwt:Issuer"] = "";
        settings["Jwt:AccessTokenMinutes"] = "0";
        settings["SeedAdmin:Email"] = "not-an-email";
        settings["SeedAdmin:Password"] = "weakvalue";
        settings["Ai:Provider"] = "Anthropic";

        var exception = Assert.Throws<InvalidOperationException>(
            () => StartupSecurityValidator.EnsureValid(Context(settings)));

        foreach (var key in new[]
                 {
                     "Jwt:Key", "Jwt:Issuer", "Jwt:AccessTokenMinutes", "SeedAdmin:Email", "SeedAdmin:Password", "Ai:ApiKey"
                 })
        {
            Assert.Contains(key, exception.Message);
        }

        Assert.DoesNotContain("short-key-value", exception.Message);
        Assert.DoesNotContain("not-an-email", exception.Message);
        Assert.DoesNotContain("weakvalue", exception.Message);
    }

    [Fact]
    public void SeedAdmin_IsIgnoredWhenAnAdminExists()
    {
        var settings = Valid();
        settings["SeedAdmin:Email"] = "";
        settings["SeedAdmin:Password"] = "";

        Assert.Empty(StartupSecurityValidator.Validate(Context(settings, adminExists: true)));
        Assert.Equal(2, StartupSecurityValidator.Validate(Context(settings)).Count);
    }

    [Theory]
    [InlineData("Email:Provider", "Log")]
    [InlineData("AllowedHosts", "*")]
    [InlineData("AllowedHosts", "")]
    [InlineData("Cors:Origins:0", "https://localhost:4200")]
    [InlineData("Cors:Origins:0", "http://app.identityhub.test")]
    [InlineData("Cors:Origins:0", "https://*.identityhub.test")]
    [InlineData("Cors:Origins:0", "")]
    [InlineData("Oidc:Issuer", "https://localhost:5001")]
    [InlineData("Oidc:Issuer", "http://id.identityhub.test")]
    [InlineData("SeedAdmin:RequirePasswordChange", "false")]
    public void UnsafeValues_FailOnlyOutsideDevelopment(string key, string value)
    {
        var settings = Valid(production: true);
        settings[key] = value;

        var problem = Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true)));

        Assert.StartsWith(key.Replace(":0", string.Empty), problem);
        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("Email:Host")]
    [InlineData("Email:Port")]
    [InlineData("Email:FromAddress")]
    public void IncompleteSmtp_FailsOutsideDevelopment(string key)
    {
        var settings = Valid(production: true);
        settings[key] = "";

        Assert.StartsWith(key, Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true))));
    }

    [Theory]
    [InlineData("Registration:SelfAssignableRoles:0", "admin")]
    [InlineData("RateLimiting:Login:PermitLimit", "0")]
    [InlineData("ForwardedHeaders:KnownProxies:0", "proxy")]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "10.0.0.0")]
    public void InvalidValues_FailInEveryEnvironment(string key, string value)
    {
        var settings = Valid();
        settings[key] = value;

        Assert.Single(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("k3J9xQ7mZ2pL5vB8", "32 bytes")]
    [InlineData("abcdeabcdeabcdeabcdeabcdeabcdeabcde", "distinct")]
    [InlineData("k3J9xQ7mZ2pL5vB8-changeme-tR4wY6nH1sD0", "placeholder")]
    public void AuditKey_WhenWeak_IsRejectedWithoutTheValue(string key, string rule)
    {
        foreach (var production in new[] { false, true })
        {
            var settings = Valid(production);
            settings["Audit:IntegrityKey"] = key;

            var problems = StartupSecurityValidator.Validate(Context(settings, production));

            Assert.Contains(problems, problem => problem.StartsWith("Audit:IntegrityKey ") && problem.Contains(rule));
            Assert.All(problems, problem => Assert.DoesNotContain(key, problem));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AuditKey_WhenMissing_FailsOnlyOutsideDevelopment(string? key)
    {
        var settings = Valid(production: true);
        settings["Audit:IntegrityKey"] = key;

        Assert.StartsWith(
            "Audit:IntegrityKey is required",
            Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true))));
        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("Audit:IntegrityKeyId", "")]
    [InlineData("Audit:VerifyIntervalMinutes", "-1")]
    [InlineData("Audit:VerifyIntervalMinutes", "daily")]
    [InlineData("Audit:ChainLockTimeoutSeconds", "0")]
    [InlineData("Audit:SearchDefaultWindowDays", "0")]
    [InlineData("Audit:SearchDefaultWindowDays", "366")]
    [InlineData("Audit:SearchDefaultWindowDays", "month")]
    [InlineData("Audit:Chain:SealExistingOnStartup", "maybe")]
    [InlineData("SessionValidation:CacheSeconds", "-1")]
    [InlineData("SessionValidation:CacheSeconds", "61")]
    [InlineData("SessionValidation:CacheSeconds", "soon")]
    [InlineData("SessionValidation:Enabled", "maybe")]
    public void NumericAndSwitchOptions_WhenInvalid_AreRejected(string key, string value)
    {
        var settings = Valid();
        settings[key] = value;

        var problem = Assert.Single(StartupSecurityValidator.Validate(Context(settings)));

        Assert.StartsWith(key, problem);
        Assert.True(value.Length < 3 || !problem.Contains(value));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("365")]
    public void AuditSearchWindow_AtTheLimits_IsAccepted(string value)
    {
        var settings = Valid();
        settings["Audit:SearchDefaultWindowDays"] = value;

        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("SessionValidation:Enabled", "false")]
    [InlineData("SessionValidation:CacheSeconds", "61")]
    public void Application_OutsideDevelopmentWithUnsafeSessionValidation_DoesNotStart(string key, string value)
    {
        using var factory = new ApiTestFactory("Production", new() { [key] = value });

        Assert.Contains(key, Assert.ThrowsAny<Exception>(() => factory.CreateHttpsClient()).ToString());
    }

    [Theory]
    [InlineData("Jwt:PreviousKeys", "Jwt:Key")]
    [InlineData("Audit:PreviousIntegrityKeys", "Audit:IntegrityKey")]
    public void PreviousKeys_FollowTheSameRulesWithoutShowingValues(string section, string active)
    {
        var settings = Valid(production: true);
        var valid = TestSecrets.NewJwtKey();

        IReadOnlyList<string> Check(string? keyId, string? key)
        {
            settings[$"{section}:0:KeyId"] = keyId;
            settings[$"{section}:0:Key"] = key;
            var problems = StartupSecurityValidator.Validate(Context(settings, production: true));
            Assert.All(problems, problem => Assert.True(string.IsNullOrEmpty(key) || !problem.Contains(key)));

            return problems;
        }

        Assert.Empty(Check("k0", valid));
        Assert.Contains("32 bytes", Assert.Single(Check("k0", "k3J9xQ7mZ2pL5vB8")));
        Assert.Contains("different from the active key", Assert.Single(Check("k0", settings[active])));
        Assert.Contains("KeyId must be unique", Assert.Single(Check("k1", valid)));
        Assert.Contains("KeyId is required", Assert.Single(Check("", valid)));
        Assert.Contains("Key is required", Assert.Single(Check("k0", "")));

        Check("k0", valid);
        settings[$"{section}:1:KeyId"] = "k0";
        settings[$"{section}:1:Key"] = valid;
        var repeated = StartupSecurityValidator.Validate(Context(settings, production: true));
        Assert.Equal(2, repeated.Count);
        Assert.All(repeated, problem => Assert.StartsWith($"{section}:1:", problem));
        Assert.All(repeated, problem => Assert.DoesNotContain(valid, problem));
    }

    [Theory]
    [InlineData("")]
    [InlineData("key 1")]
    [InlineData("k1.2")]
    [InlineData("k12345678901234567890123456789012")]
    public void JwtKeyId_WithAnInvalidFormat_IsRejected(string keyId)
    {
        var settings = Valid();
        settings["Jwt:KeyId"] = keyId;

        Assert.StartsWith("Jwt:KeyId", Assert.Single(StartupSecurityValidator.Validate(Context(settings))));
    }

    [Theory]
    [InlineData("14", null, false)]
    [InlineData("15", null, true)]
    [InlineData("35", "35", false)]
    [InlineData("36", "35", true)]
    [InlineData("soon", null, false)]
    public void KeyRetention_MustOutliveTheLongestToken(string retention, string? refreshDays, bool isValid)
    {
        var settings = Valid();
        settings["Oidc:RetiredKeyRetentionDays"] = retention;
        settings["Oidc:RefreshTokenLifetimeDays"] = refreshDays ?? "14";

        var problems = StartupSecurityValidator.Validate(Context(settings));

        Assert.Equal(isValid, problems.Count == 0);
        Assert.All(problems, problem => Assert.StartsWith("Oidc:RetiredKeyRetentionDays", problem));
    }

    [Fact]
    public void Application_WithAShortKeyRetention_DoesNotStart()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["Oidc:RetiredKeyRetentionDays"] = "3" });

        Assert.Contains(
            "Oidc:RetiredKeyRetentionDays", Assert.ThrowsAny<Exception>(() => factory.CreateHttpsClient()).ToString());
    }

    [Theory]
    [InlineData("Backup:Enabled", "sometimes")]
    [InlineData("Backup:IntervalHours", "0")]
    [InlineData("Backup:Retain", "0")]
    [InlineData("Oidc:KeyRotationDays", "-1")]
    [InlineData("Auth:RefreshTokenReuseGraceSeconds", "61")]
    [InlineData("Auth:RefreshTokenReuseGraceSeconds", "-1")]
    [InlineData("Cleanup:IntervalHours", "0")]
    [InlineData("Cleanup:RefreshTokenRetentionDays", "0")]
    [InlineData("Cleanup:OidcRetentionDays", "0")]
    [InlineData("Cleanup:BatchSize", "0")]
    public void OperationalOptions_WhenInvalid_AreRejected(string key, string value)
    {
        var settings = Valid();
        settings[key] = value;

        Assert.StartsWith(key, Assert.Single(StartupSecurityValidator.Validate(Context(settings))));
    }

    [Fact]
    public void CleanupEnabled_FalseIsRejectedOutsideDevelopment()
    {
        var settings = Valid(production: true);
        settings["Cleanup:Enabled"] = "false";

        Assert.Contains(
            "Cleanup:Enabled",
            Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true))));
        Assert.Empty(StartupSecurityValidator.Validate(Context(Valid())));
    }

    [Fact]
    public void BackupPath_IsRequiredAndMustBeWritableOnlyWhenEnabled()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"identityhub-validator-{Guid.NewGuid():N}");
        var file = Path.Combine(folder, "file");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, string.Empty);
        var settings = Valid();

        IReadOnlyList<string> Check(string enabled, string path)
        {
            settings["Backup:Enabled"] = enabled;
            settings["Backup:Path"] = path;

            return StartupSecurityValidator.Validate(Context(settings));
        }

        try
        {
            Assert.Empty(Check("false", ""));
            Assert.Contains("is required", Assert.Single(Check("true", "")));
            Assert.Contains("writable directory", Assert.Single(Check("true", file)));
            Assert.Empty(Check("true", Path.Combine(folder, "backups")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void RateLimitingEnabled_FalseIsRejectedOutsideDevelopment()
    {
        var settings = Valid(production: true);
        settings["RateLimiting:Enabled"] = "false";

        Assert.Equal(
            "RateLimiting:Enabled can be false only in Development.",
            Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true))));
        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("App:ClientBaseUrl", "http://app.identityhub.test")]
    [InlineData("App:ClientBaseUrl", "https://localhost:4200")]
    [InlineData("App:ClientBaseUrl", "https://127.0.0.2")]
    [InlineData("App:ClientBaseUrl", "https://[::1]:4200")]
    [InlineData("App:ClientBaseUrl", "https://0.0.0.0")]
    [InlineData("App:ClientBaseUrl", "https://app.localhost")]
    [InlineData("App:ClientBaseUrl", "https://intranet.local")]
    [InlineData("App:ClientBaseUrl", "app.identityhub.test")]
    [InlineData("App:ClientBaseUrl", "")]
    [InlineData("Oidc:LoginUiUrl", "https://localhost:4200")]
    [InlineData("Oidc:LoginUiUrl", "http://app.identityhub.test")]
    [InlineData("Oidc:LoginUiUrl", "https://login.local")]
    [InlineData("AllowedHosts", "localhost")]
    [InlineData("AllowedHosts", "api.identityhub.test;localhost")]
    [InlineData("AllowedHosts", "api.identityhub.test;;app.identityhub.test")]
    [InlineData("AllowedHosts", "api.identityhub.test;*")]
    [InlineData("AllowedHosts", "api*.identityhub.test")]
    [InlineData("AllowedHosts", "*.*.identityhub.test")]
    [InlineData("AllowedHosts", "127.0.0.1")]
    [InlineData("AllowedHosts", "[::1]")]
    [InlineData("AllowedHosts", "0.0.0.0")]
    [InlineData("AllowedHosts", "[::]")]
    [InlineData("AllowedHosts", "*.localhost")]
    [InlineData("AllowedHosts", "printer.local")]
    [InlineData("AllowedHosts", "localhost:5001")]
    [InlineData("Cors:Origins:0", "https://app.local")]
    [InlineData("Oidc:Issuer", "https://id.localhost")]
    [InlineData("Oidc:Issuer", "https://127.0.0.5")]
    public void LocalOrUnsafeAddresses_FailOnlyOutsideDevelopment(string key, string value)
    {
        var settings = Valid(production: true);
        settings[key] = value;

        var problem = Assert.Single(StartupSecurityValidator.Validate(Context(settings, production: true)));

        Assert.StartsWith(key.Replace(":0", string.Empty), problem);
        Assert.True(value.Length < 3 || !problem.Contains(value), problem);
        Assert.Empty(StartupSecurityValidator.Validate(Context(settings)));
    }

    [Theory]
    [InlineData("api.identityhub.test")]
    [InlineData("*.identityhub.test")]
    [InlineData("api.identityhub.test;*.identityhub.test")]
    [InlineData("api.identityhub.test; app.identityhub.test")]
    [InlineData("203.0.113.10")]
    public void PublicHosts_AndSubdomainWildcards_AreAccepted(string hosts)
    {
        var settings = Valid(production: true);
        settings["AllowedHosts"] = hosts;

        Assert.Empty(StartupSecurityValidator.Validate(Context(settings, production: true)));
    }

    [Fact]
    public void MixedHostList_ReportsEachRuleOnceWithoutValues()
    {
        var settings = Valid(production: true);
        settings["AllowedHosts"] = "api.identityhub.test;;localhost;*;printer.local";

        var problems = StartupSecurityValidator.Validate(Context(settings, production: true));

        Assert.Equal(3, problems.Count);
        Assert.All(problems, problem => Assert.StartsWith("AllowedHosts must not contain", problem));
        Assert.All(problems, problem => Assert.DoesNotContain("printer", problem));
    }

    [Fact]
    public void DeploymentProblems_AreListedInOneExceptionWithoutValues()
    {
        var settings = Valid(production: true);
        settings["RateLimiting:Enabled"] = "false";
        settings["App:ClientBaseUrl"] = "http://localhost:4200";
        settings["Oidc:LoginUiUrl"] = "http://127.0.0.1:4200";
        settings["AllowedHosts"] = "localhost";
        settings["RateLimiting:Ipv6PrefixLength"] = "32";

        var exception = Assert.Throws<InvalidOperationException>(
            () => StartupSecurityValidator.EnsureValid(Context(settings, production: true)));

        foreach (var key in new[]
                 {
                     "RateLimiting:Enabled", "App:ClientBaseUrl", "Oidc:LoginUiUrl", "AllowedHosts",
                     "RateLimiting:Ipv6PrefixLength"
                 })
        {
            Assert.Contains(key, exception.Message);
        }

        Assert.DoesNotContain("localhost:4200", exception.Message);
        Assert.DoesNotContain("127.0.0.1", exception.Message);
    }

    [Theory]
    [InlineData("47")]
    [InlineData("129")]
    [InlineData("wide")]
    public void Ipv6PrefixLength_OutOfRange_IsRejectedInEveryEnvironment(string value)
    {
        var settings = Valid();
        settings["RateLimiting:Ipv6PrefixLength"] = value;

        Assert.StartsWith("RateLimiting:Ipv6PrefixLength", Assert.Single(StartupSecurityValidator.Validate(Context(settings))));
    }

    [Fact]
    public void RequireEmailConfirmation_MustBeABoolean()
    {
        var settings = Valid();
        settings["Registration:RequireEmailConfirmation"] = "maybe";

        Assert.StartsWith(
            "Registration:RequireEmailConfirmation", Assert.Single(StartupSecurityValidator.Validate(Context(settings))));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST.", true)]
    [InlineData("app.localhost", true)]
    [InlineData("printer.local", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("127.10.20.30", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("[::]", true)]
    [InlineData("::", true)]
    [InlineData("app.identityhub.test", false)]
    [InlineData("localhost.identityhub.test", false)]
    [InlineData("local", false)]
    [InlineData("203.0.113.10", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("", false)]
    public void LocalHost_FollowsOneDefinition(string host, bool expected)
    {
        Assert.Equal(expected, LocalHost.IsLocal(host));
    }

    [Fact]
    public void Application_WithoutJwtKey_DoesNotStart()
    {
        using var factory = new ApiTestFactory(overrides: new() { ["Jwt:Key"] = "" });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateHttpsClient());

        Assert.Contains("Jwt:Key is required", exception.ToString());
        Assert.DoesNotContain(factory.AdminPassword, exception.ToString());
    }
}
