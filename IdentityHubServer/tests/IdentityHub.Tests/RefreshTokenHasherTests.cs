using IdentityHub.Domain.Security;

namespace IdentityHub.Tests;

public class RefreshTokenHasherTests
{
    [Fact]
    public void Hash_IsDeterministicLowercaseHexOfLength64()
    {
        var first = RefreshTokenHasher.Hash("sample-refresh-token");
        var second = RefreshTokenHasher.Hash("sample-refresh-token");

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }

    [Fact]
    public void Hash_DifferentTokens_ProduceDifferentHashes()
    {
        Assert.NotEqual(
            RefreshTokenHasher.Hash("token-a"),
            RefreshTokenHasher.Hash("token-b"));
    }
}
