using System.Security.Claims;
using System.Text.Json;
using IdentityHub.Api.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityHub.Tests;

public class ApiKeyReadOnlyMiddlewareTests
{
    private static async Task<(HttpContext Context, bool NextCalled)> InvokeAsync(string method, string? scope, string authMethod = "api_key")
    {
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = method;
        context.Response.Body = new MemoryStream();

        if (scope is not null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", "user-1"),
                new Claim(ApiKeyAuthenticationDefaults.AuthMethodClaim, authMethod),
                new Claim(ApiKeyAuthenticationDefaults.ScopeClaim, scope)
            ], "test"));
        }

        var nextCalled = false;
        var middleware = new ApiKeyReadOnlyMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context, services.GetRequiredService<IProblemDetailsService>());

        return (context, nextCalled);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task ReadOnlyKey_BlocksWriteMethods(string method)
    {
        var (context, nextCalled) = await InvokeAsync(method, "ReadOnly");

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("api_key_read_only", document.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public async Task ReadOnlyKey_AllowsSafeMethods(string method)
    {
        var (_, nextCalled) = await InvokeAsync(method, "ReadOnly");

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task FullAccessKey_AllowsWrites()
    {
        var (_, nextCalled) = await InvokeAsync("POST", "FullAccess");

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task JwtUser_IsNotAffected()
    {
        var (anonymous, anonymousNext) = await InvokeAsync("POST", null);
        var (_, jwtNext) = await InvokeAsync("DELETE", "ReadOnly", "password");

        Assert.True(anonymousNext);
        Assert.True(jwtNext);
        Assert.Equal(StatusCodes.Status200OK, anonymous.Response.StatusCode);
    }
}
