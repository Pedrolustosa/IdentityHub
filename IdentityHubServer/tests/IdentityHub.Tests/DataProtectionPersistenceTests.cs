using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using IdentityHub.Api.Configuration;
using IdentityHub.Infrastructure.Security;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;

namespace IdentityHub.Tests;

public class DataProtectionPersistenceTests
{
    [Fact]
    public void ResetToken_SurvivesRestartWithSameKeys()
    {
        using var folder = new TemporaryFolder();
        var keys = Path.Combine(folder.Root, "dp");
        var first = BuildProtector(keys, "IdentityHub.Tests");
        var payload = first.Protect("reset-token-value");

        var second = BuildProtector(keys, "IdentityHub.Tests");

        Assert.Equal("reset-token-value", second.Unprotect(payload));
        Assert.NotEmpty(Directory.GetFiles(keys));
    }

    [Fact]
    public void ResetToken_RejectedWithDifferentApplicationName()
    {
        using var folder = new TemporaryFolder();
        var keys = Path.Combine(folder.Root, "dp");
        var payload = BuildProtector(keys, "IdentityHub.A").Protect("secret");

        Assert.ThrowsAny<CryptographicException>(() => BuildProtector(keys, "IdentityHub.B").Unprotect(payload));
    }

    [Fact]
    public void CertificateMode_EncryptsKeyMaterial()
    {
        using var folder = new TemporaryFolder();
        var keys = Path.Combine(folder.Root, "dp");
        var password = TestSecrets.NewPassword();
        var certificatePath = Path.Combine(folder.Root, "dp.pfx");
        File.WriteAllBytes(certificatePath, CreateCertificate(password));

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DataProtection:KeysPath"] = keys,
            ["DataProtection:ApplicationName"] = "IdentityHub.Cert",
            ["DataProtection:KeyLifetimeDays"] = "90",
            ["DataProtection:ProtectionMode"] = "Certificate",
            ["DataProtection:CertificatePath"] = certificatePath,
            ["DataProtection:CertificatePassword"] = password
        }).Build();
        var environment = Mock.Of<IHostEnvironment>(item =>
            item.EnvironmentName == Environments.Development && item.ContentRootPath == folder.Root);

        services.AddLogging();
        services.AddPersistedDataProtection(configuration, environment);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("probe").Protect("value");

        var xml = Directory.GetFiles(keys, "*.xml").Select(File.ReadAllText).Single();
        Assert.True(
            xml.Contains("EncryptedValue", StringComparison.Ordinal)
            || xml.Contains("encryptedKey", StringComparison.OrdinalIgnoreCase),
            "Key material should be encrypted at rest.");
        Assert.DoesNotContain("<masterKey", xml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validator_RejectsNoneOutsideDevelopmentWithoutAllow()
    {
        var settings = TestSecrets.Settings(Path.GetTempPath(), TestSecrets.NewPassword());
        settings["Jwt:Issuer"] = "IdentityHub";
        settings["Jwt:Audience"] = "IdentityHub.Client";
        settings["Jwt:AccessTokenMinutes"] = "15";
        settings["Oidc:Issuer"] = "https://id.identityhub.test";
        foreach (var (key, value) in TestSecrets.ProductionSettings())
        {
            settings[key] = value;
        }

        settings["DataProtection:ProtectionMode"] = "None";
        settings["DataProtection:AllowUnprotectedKeys"] = "false";

        var problems = StartupSecurityValidator.Validate(new StartupSecurityContext(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            IsDevelopment: false,
            AdminExists: true,
            new PasswordOptions { RequiredLength = 8, RequireNonAlphanumeric = false }));

        Assert.Contains(problems, problem => problem.Contains("DataProtection:ProtectionMode", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_AllowsNoneWithExplicitRiskAndLogsWarning()
    {
        var settings = TestSecrets.Settings(Path.GetTempPath(), TestSecrets.NewPassword());
        settings["Jwt:Issuer"] = "IdentityHub";
        settings["Jwt:Audience"] = "IdentityHub.Client";
        settings["Jwt:AccessTokenMinutes"] = "15";
        settings["Oidc:Issuer"] = "https://localhost:5001";
        foreach (var (key, value) in TestSecrets.ProductionSettings())
        {
            settings[key] = value;
        }

        settings["DataProtection:AllowUnprotectedKeys"] = "true";

        Assert.Empty(StartupSecurityValidator.Validate(new StartupSecurityContext(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            IsDevelopment: false,
            AdminExists: true,
            new PasswordOptions { RequiredLength = 8, RequireNonAlphanumeric = false })));

        var logger = new Mock<ILogger>();
        DataProtectionSetup.LogUnprotectedKeysIfNeeded(
            Mock.Of<IHostEnvironment>(item => item.EnvironmentName == Environments.Production),
            new DataProtectionSettings { ProtectionMode = "None", AllowUnprotectedKeys = true },
            logger.Object);

        logger.Verify(
            item => item.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state != null && state.ToString()!.Contains("DATA_PROTECTION_KEYS_UNPROTECTED")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public void Validator_RejectsDpapiOutsideWindows()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var settings = TestSecrets.Settings(Path.GetTempPath(), TestSecrets.NewPassword());
        settings["DataProtection:ProtectionMode"] = "Dpapi";

        var problems = StartupSecurityValidator.Validate(new StartupSecurityContext(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            IsDevelopment: true,
            AdminExists: true,
            new PasswordOptions()));

        Assert.Contains(problems, problem => problem.Contains("Dpapi", StringComparison.Ordinal));
    }

    private static IDataProtector BuildProtector(string keysPath, string applicationName)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DataProtection:KeysPath"] = keysPath,
            ["DataProtection:ApplicationName"] = applicationName,
            ["DataProtection:KeyLifetimeDays"] = "90",
            ["DataProtection:ProtectionMode"] = "None"
        }).Build();
        var environment = Mock.Of<IHostEnvironment>(item =>
            item.EnvironmentName == Environments.Development && item.ContentRootPath == Path.GetTempPath());

        services.AddLogging();
        services.AddPersistedDataProtection(configuration, environment);
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>().CreateProtector("reset");
    }

    private static byte[] CreateCertificate(string password)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=IdentityHub.DataProtection", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        return certificate.Export(X509ContentType.Pfx, password);
    }
}
