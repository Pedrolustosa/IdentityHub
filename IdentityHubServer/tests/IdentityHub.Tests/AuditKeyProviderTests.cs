using System.Text;
using IdentityHub.Infrastructure.Audit;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class AuditKeyProviderTests
{
    private static AuditKeyProvider Create(string integrityKey, string jwtKey, string environment = "Development") => new(
        Options.Create(new AuditSettings { IntegrityKey = integrityKey }),
        Options.Create(new JwtSettings { Key = jwtKey }),
        Mock.Of<IHostEnvironment>(item => item.EnvironmentName == environment));

    [Fact]
    public void Key_NotConfiguredInDevelopment_IsDerivedAndStable()
    {
        var jwtKey = TestSecrets.NewJwtKey();
        var derived = Create("", jwtKey).Key;

        Assert.Equal(AuditKeyProvider.KeySizeInBytes, derived.Length);
        Assert.Equal(derived, Create("", jwtKey).Key);
        Assert.NotEqual(derived, Create("", TestSecrets.NewJwtKey()).Key);
        Assert.NotEqual(Encoding.UTF8.GetBytes(jwtKey), derived);
    }

    [Fact]
    public void Key_Configured_IsUsedInsteadOfTheDerivedOne()
    {
        var integrityKey = TestSecrets.NewJwtKey();

        Assert.Equal(Encoding.UTF8.GetBytes(integrityKey), Create(integrityKey, TestSecrets.NewJwtKey(), "Production").Key);
    }

    [Fact]
    public void Key_NotConfiguredOutsideDevelopment_ThrowsWithoutValues()
    {
        var jwtKey = TestSecrets.NewJwtKey();

        var exception = Assert.Throws<InvalidOperationException>(() => Create("", jwtKey, "Production").Key);

        Assert.Contains("Audit:IntegrityKey", exception.Message);
        Assert.DoesNotContain(jwtKey, exception.ToString());
    }
}
