using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class ServiceRegistrationTests
{
    [Fact]
    public void Program_RegistersTheClockOnceAndResolvesTheMemoryCache()
    {
        var clocks = -1;
        using var factory = new ApiTestFactory(
            configure: services => clocks = services.Count(service => service.ServiceType == typeof(TimeProvider)));
        using var client = factory.CreateHttpsClient();

        Assert.Equal(1, clocks);
        Assert.Same(TimeProvider.System, factory.Services.GetRequiredService<TimeProvider>());
        Assert.NotNull(factory.Services.GetRequiredService<IMemoryCache>());
    }

    [Fact]
    public void IdentityCapabilities_ResolveToOneInstancePerScope()
    {
        using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var accounts = services.GetRequiredService<IAccountService>();

        Assert.IsType<IdentityService>(accounts);
        Assert.Same(accounts, services.GetRequiredService<IdentityService>());
        Assert.Same(accounts, services.GetRequiredService<IRoleService>());
        Assert.Same(accounts, services.GetRequiredService<IProfileService>());
        Assert.Same(accounts, services.GetRequiredService<ICredentialService>());
        Assert.Same(accounts, services.GetRequiredService<ITwoFactorService>());

        using var other = factory.Services.CreateScope();
        Assert.NotSame(accounts, other.ServiceProvider.GetRequiredService<ICredentialService>());
    }
}
