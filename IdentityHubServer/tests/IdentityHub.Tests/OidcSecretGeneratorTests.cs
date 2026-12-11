using IdentityHub.Application.Common;

namespace IdentityHub.Tests;

public class OidcSecretGeneratorTests
{
    [Fact]
    public void Generate_ReturnsBase64UrlOf48Bytes()
    {
        var secret = OidcSecretGenerator.Generate();

        Assert.Equal(64, secret.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", secret);
    }

    [Fact]
    public void Generate_ReturnsUniqueValues()
    {
        var secrets = Enumerable.Range(0, 100).Select(_ => OidcSecretGenerator.Generate()).ToHashSet();

        Assert.Equal(100, secrets.Count);
    }
}
