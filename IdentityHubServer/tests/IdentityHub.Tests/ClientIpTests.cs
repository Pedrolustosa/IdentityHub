using System.Net;
using IdentityHub.Api.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public class ClientIpTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("::1", "127.0.0.1")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("::ffff:127.0.0.1", "127.0.0.1")]
    [InlineData("2001:db8::5", "2001:db8::5")]
    [InlineData("fe80::1%12", "fe80::1")]
    public void GetClientIp_NormalizesTheRemoteAddress(string remote, string expected)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);

        Assert.Equal(expected, context.GetClientIp());
    }

    [Fact]
    public void GetClientIp_WithoutRemoteAddress_ReturnsNull()
    {
        Assert.Null(new DefaultHttpContext().GetClientIp());
    }

    [Fact]
    public async Task ForwardedFor_FromLoopbackProxy_UsesTheClientAddress()
    {
        var context = await RunForwardedHeadersAsync("::1", "198.51.100.20");

        Assert.Equal("198.51.100.20", context.GetClientIp());
    }

    [Fact]
    public async Task ForwardedFor_FromConfiguredProxy_UsesTheClientAddress()
    {
        var context = await RunForwardedHeadersAsync("10.0.0.5", "198.51.100.20", knownProxy: "10.0.0.5");

        Assert.Equal("198.51.100.20", context.GetClientIp());
    }

    [Fact]
    public async Task ForwardedFor_FromUntrustedClient_IsIgnored()
    {
        var context = await RunForwardedHeadersAsync("203.0.113.9", "198.51.100.20");

        Assert.Equal("203.0.113.9", context.GetClientIp());
    }

    private static async Task<HttpContext> RunForwardedHeadersAsync(string remote, string forwardedFor, string? knownProxy = null)
    {
        var settings = new Dictionary<string, string?>();

        if (knownProxy is not null)
        {
            settings["ForwardedHeaders:KnownProxies:0"] = knownProxy;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddForwardedHeadersSupport(configuration).BuildServiceProvider();
        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>(),
            services.GetRequiredService<IOptions<ForwardedHeadersOptions>>());

        var context = new DefaultHttpContext { RequestServices = services };
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;

        await middleware.Invoke(context);

        return context;
    }
}
