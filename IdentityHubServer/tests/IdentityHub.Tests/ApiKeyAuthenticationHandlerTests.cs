using System.Text.Encodings.Web;
using IdentityHub.Api.Authentication;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Entities;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class ApiKeyAuthenticationHandlerTests
{
    private readonly Mock<IApiKeyRepository> apiKeys = new();
    private readonly Mock<IAccountService> accountService = new();
    private readonly ApiKeyGenerator generator = new();
    private readonly GeneratedApiKey generated;
    private readonly ApiKey apiKey;

    public ApiKeyAuthenticationHandlerTests()
    {
        generated = generator.Generate();
        apiKey = new ApiKey
        {
            Id = Guid.NewGuid(),
            UserId = "user-1",
            Name = "CI",
            Prefix = generated.Prefix,
            KeyHash = generated.Hash,
            Scope = ApiKeyScope.ReadOnly,
            CreatedAt = DateTime.UtcNow.AddDays(-1)
        };

        apiKeys.Setup(repository => repository.GetByHashAsync(generated.Hash, It.IsAny<CancellationToken>())).ReturnsAsync(apiKey);
        accountService.Setup(service => service.FindByIdAsync("user-1"))
            .ReturnsAsync(new UserDto("user-1", "Test User", "test@identityhub.dev", null, ["User", "Admin"]));
        accountService.Setup(service => service.IsActiveAsync("user-1")).ReturnsAsync(true);
    }

    private async Task<AuthenticateResult> AuthenticateAsync(string? key)
    {
        var options = new Mock<IOptionsMonitor<AuthenticationSchemeOptions>>();
        options.Setup(monitor => monitor.Get(It.IsAny<string>())).Returns(new AuthenticationSchemeOptions());

        var handler = new ApiKeyAuthenticationHandler(
            options.Object, NullLoggerFactory.Instance, UrlEncoder.Default, apiKeys.Object, generator, accountService.Object);

        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;

        if (key is not null)
        {
            context.Request.Headers[ApiKeyAuthenticationDefaults.HeaderName] = key;
        }

        await handler.InitializeAsync(
            new AuthenticationScheme(ApiKeyAuthenticationDefaults.Scheme, null, typeof(ApiKeyAuthenticationHandler)), context);

        return await handler.AuthenticateAsync();
    }

    [Fact]
    public async Task ValidKey_AuthenticatesWithCurrentRoles()
    {
        var result = await AuthenticateAsync(generated.Key);

        Assert.True(result.Succeeded);
        var principal = result.Principal!;
        Assert.Equal("user-1", principal.FindFirst("sub")?.Value);
        Assert.Equal("test@identityhub.dev", principal.FindFirst("email")?.Value);
        Assert.Equal("Test User", principal.Identity!.Name);
        Assert.True(principal.IsInRole("Admin"));
        Assert.True(principal.IsInRole("User"));
        Assert.Equal("api_key", principal.FindFirst("auth_method")?.Value);
        Assert.Equal(apiKey.Id.ToString(), principal.FindFirst("api_key_id")?.Value);
        Assert.Equal("ReadOnly", principal.FindFirst("api_key_scope")?.Value);
        Assert.NotNull(apiKey.LastUsedAt);
        Assert.Equal("127.0.0.1", apiKey.LastUsedIp);
        apiKeys.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task MissingHeader_ReturnsNoResult()
    {
        var result = await AuthenticateAsync(null);

        Assert.True(result.None);
    }

    [Fact]
    public async Task RevokedKey_FailsWithGenericMessage()
    {
        apiKey.RevokedAt = DateTime.UtcNow.AddMinutes(-1);

        await AssertGenericFailureAsync(generated.Key);
    }

    [Fact]
    public async Task ExpiredKey_FailsWithGenericMessage()
    {
        apiKey.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);

        await AssertGenericFailureAsync(generated.Key);
    }

    [Fact]
    public async Task UnknownKey_FailsWithGenericMessage()
    {
        await AssertGenericFailureAsync(generator.Generate().Key);
    }

    [Fact]
    public async Task DeactivatedOwner_FailsWithGenericMessage()
    {
        accountService.Setup(service => service.IsActiveAsync("user-1")).ReturnsAsync(false);

        await AssertGenericFailureAsync(generated.Key);
    }

    [Fact]
    public async Task MissingOwner_FailsWithGenericMessage()
    {
        accountService.Setup(service => service.FindByIdAsync("user-1")).ReturnsAsync((UserDto?)null);

        await AssertGenericFailureAsync(generated.Key);
    }

    [Fact]
    public async Task RecentUsage_IsNotWrittenAgain()
    {
        apiKey.LastUsedAt = DateTime.UtcNow.AddSeconds(-30);
        apiKey.LastUsedIp = "10.0.0.1";

        var result = await AuthenticateAsync(generated.Key);

        Assert.True(result.Succeeded);
        Assert.Equal("10.0.0.1", apiKey.LastUsedIp);
        apiKeys.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UsageWriteFailure_DoesNotFailAuthentication()
    {
        apiKeys.Setup(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"));

        var result = await AuthenticateAsync(generated.Key);

        Assert.True(result.Succeeded);
    }

    private async Task AssertGenericFailureAsync(string key)
    {
        var result = await AuthenticateAsync(key);

        Assert.False(result.Succeeded);
        Assert.False(result.None);
        Assert.Equal(ApiKeyAuthenticationHandler.FailureMessage, result.Failure!.Message);
        apiKeys.Verify(repository => repository.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
