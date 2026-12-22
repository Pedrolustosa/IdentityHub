using IdentityHub.Domain.Entities;
using IdentityHub.Infrastructure.Services;

namespace IdentityHub.Tests;

public class ApiKeyGeneratorTests
{
    private readonly ApiKeyGenerator generator = new();

    [Fact]
    public void Generate_ReturnsKeyWithExpectedFormat()
    {
        var generated = generator.Generate();

        Assert.StartsWith("ihk_", generated.Key);
        Assert.Equal(44, generated.Key.Length);
        Assert.Matches("^ihk_[A-Za-z0-9_-]{40}$", generated.Key);
        Assert.Equal(generated.Key[..8], generated.Prefix);
    }

    [Fact]
    public void Generate_NeverRepeatsKeys()
    {
        var keys = Enumerable.Range(0, 200).Select(_ => generator.Generate().Key).ToHashSet();

        Assert.Equal(200, keys.Count);
    }

    [Fact]
    public void ComputeHash_IsDeterministicAndDifferentFromKey()
    {
        var generated = generator.Generate();

        Assert.Equal(generated.Hash, generator.ComputeHash(generated.Key));
        Assert.Matches("^[0-9a-f]{64}$", generated.Hash);
        Assert.NotEqual(generated.Key, generated.Hash);
        Assert.DoesNotContain(generated.Key[4..], generated.Hash);
    }

    [Fact]
    public void TryRecordUsage_WithinOneMinute_DoesNotRecordAgain()
    {
        var now = DateTime.UtcNow;
        var apiKey = TestApiKeys.Create();

        Assert.True(apiKey.TryRecordUsage(now, "10.0.0.1"));
        Assert.False(apiKey.TryRecordUsage(now.AddSeconds(59), "10.0.0.2"));
        Assert.Equal(now, apiKey.LastUsedAt);
        Assert.Equal("10.0.0.1", apiKey.LastUsedIp);
        Assert.True(apiKey.TryRecordUsage(now.AddMinutes(1), "10.0.0.3"));
        Assert.Equal("10.0.0.3", apiKey.LastUsedIp);
    }
}
