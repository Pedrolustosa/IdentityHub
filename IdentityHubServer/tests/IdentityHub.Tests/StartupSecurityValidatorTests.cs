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
    [InlineData("SessionValidation:Enabled", "false")]
    [InlineData("SessionValidation:CacheSeconds", "61")]
    public void Application_OutsideDevelopmentWithUnsafeSessionValidation_DoesNotStart(string key, string value)
    {
        using var factory = new ApiTestFactory("Production", new() { [key] = value });

        Assert.Contains(key, Assert.ThrowsAny<Exception>(() => factory.CreateHttpsClient()).ToString());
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
