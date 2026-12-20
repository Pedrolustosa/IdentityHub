using System.Net;
using IdentityHub.Api.Extensions;

namespace IdentityHub.Tests;

public class ClientPartitionKeyTests
{
    private static Dictionary<string, string?> Limit(string policy, int permits) =>
        new() { [$"RateLimiting:{policy}:PermitLimit"] = permits.ToString() };

    [Theory]
    [InlineData("203.0.113.7", 64, "203.0.113.7")]
    [InlineData("127.0.0.2", 64, "127.0.0.2")]
    [InlineData("::ffff:203.0.113.7", 64, "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", 64, "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::1", 64, "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff::9", 64, "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:3::1", 64, "2001:db8:1:3::/64")]
    [InlineData("2001:db8:1:2ff::1", 56, "2001:db8:1:200::/56")]
    [InlineData("2001:db8:1:2:3:4:5:6", 48, "2001:db8:1::/48")]
    [InlineData("2001:db8:1:2:3:4:5:6", 128, "2001:db8:1:2:3:4:5:6/128")]
    [InlineData("2001:db8:1:2:3:4:5:6", 63, "2001:db8:1:2::/63")]
    [InlineData("fe80::1%12", 64, "fe80::/64")]
    public void From_GroupsIpv6ByPrefixAndKeepsIpv4(string address, int prefix, string expected)
    {
        Assert.Equal(expected, ClientPartitionKey.From(IPAddress.Parse(address), prefix));
    }

    [Fact]
    public void From_WithoutAnAddress_UsesAFixedKey()
    {
        Assert.Equal("unknown", ClientPartitionKey.From(null));
    }

    [Theory]
    [InlineData(47)]
    [InlineData(129)]
    [InlineData(0)]
    public void From_WithAPrefixOutOfRange_Throws(int prefix)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClientPartitionKey.From(IPAddress.IPv6Loopback, prefix));
    }

    [Theory]
    [InlineData("Login", "/api/auth/login")]
    [InlineData("Register", "/api/auth/register")]
    public async Task AddressesOfTheSameIpv6Network_ShareTheLimit(string policy, string url)
    {
        using var factory = new ApiTestFactory(overrides: Limit(policy, 1));
        using var client = factory.CreateHttpsClient();

        Task<HttpResponseMessage> Send(string ip) => ApiTestFactory.SendAsync(
            client, HttpMethod.Post, url, new { }, null, (ApiTestFactory.RemoteIpHeader, ip));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("2001:db8:1:2::1")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Send("2001:db8:1:2:ffff::9")).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("2001:db8:1:3::1")).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("203.0.113.1")).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("203.0.113.2")).StatusCode);
    }

    [Fact]
    public async Task ConfiguredPrefixLength_ChangesTheGrouping()
    {
        var overrides = Limit("Login", 1);
        overrides["RateLimiting:Ipv6PrefixLength"] = "128";
        using var factory = new ApiTestFactory(overrides: overrides);
        using var client = factory.CreateHttpsClient();

        Task<HttpResponseMessage> Send(string ip) => ApiTestFactory.SendAsync(
            client, HttpMethod.Post, "/api/auth/login", new { }, null, (ApiTestFactory.RemoteIpHeader, ip));

        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("2001:db8:1:2::1")).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await Send("2001:db8:1:2::2")).StatusCode);
    }
}
