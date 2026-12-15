using System.Net;
using IdentityHub.Api.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;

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

    [Theory]
    [InlineData("::1", null, "10.0.0.0/8", "127.0.0.1")]
    [InlineData("10.0.0.5", null, "10.0.0.0/8", "198.51.100.20")]
    [InlineData("10.0.0.5", "10.0.0.5", null, "198.51.100.20")]
    public async Task ForwardedFor_InProduction_TrustsOnlyConfiguredSources(
        string remote, string? knownProxy, string? knownNetwork, string expected)
    {
        var context = await RunForwardedHeadersAsync(remote, "198.51.100.20", knownProxy, knownNetwork, "Production");

        Assert.Equal(expected, context.GetClientIp());
    }

    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Production", null, false)]
    [InlineData("Production", "10.0.0.5", true)]
    public void ForwardedHeaders_AreAppliedOnlyWithTrustedSources(string environment, string? proxy, bool expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ForwardedHeaders:KnownProxies:0"] = proxy })
            .Build();

        Assert.Equal(
            expected, ServiceCollectionExtensions.TrustsForwardedHeaders(configuration, CreateEnvironment(environment)));
    }

    private static IHostEnvironment CreateEnvironment(string name) =>
        Mock.Of<IHostEnvironment>(item => item.EnvironmentName == name);

    private static async Task<HttpContext> RunForwardedHeadersAsync(
        string remote, string forwardedFor, string? knownProxy = null, string? knownNetwork = null,
        string environment = "Development")
    {
        var settings = new Dictionary<string, string?>();

        if (knownProxy is not null)
        {
            settings["ForwardedHeaders:KnownProxies:0"] = knownProxy;
        }

        if (knownNetwork is not null)
        {
            settings["ForwardedHeaders:KnownNetworks:0"] = knownNetwork;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddForwardedHeadersSupport(configuration, CreateEnvironment(environment))
            .BuildServiceProvider();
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
