using System.Net;
using System.Text;
using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public class AnthropicAiClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static AnthropicAiClient Create(AiSettings settings, HttpMessageHandler? handler = null)
    {
        var http = new HttpClient(handler ?? new StubHandler(HttpStatusCode.OK, "{}"))
        {
            BaseAddress = new Uri("https://api.anthropic.test/")
        };

        return new AnthropicAiClient(http, Options.Create(settings), NullLogger<AnthropicAiClient>.Instance);
    }

    private static AiSettings Enabled() => new() { Provider = "Anthropic", Model = "test-model", ApiKey = "test-key" };

    [Theory]
    [InlineData("Disabled", "test-key", false)]
    [InlineData("Anthropic", "", false)]
    [InlineData("Anthropic", "test-key", true)]
    public void IsEnabled_DependsOnProviderAndKey(string provider, string key, bool expected)
    {
        var client = Create(new AiSettings { Provider = provider, Model = "test-model", ApiKey = key });

        Assert.Equal(expected, client.IsEnabled);
    }

    [Fact]
    public async Task Send_WhenProviderFails_ReturnsUnavailableWithoutBody()
    {
        var client = Create(Enabled(), new StubHandler(HttpStatusCode.InternalServerError, """{"error":"provider secret detail"}"""));

        var result = await client.SendAsync("system", [], [], CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.AiUnavailable, result.Code);
        Assert.DoesNotContain("provider secret detail", result.Error);
    }

    [Fact]
    public async Task Send_ParsesTextAndToolCalls()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """
            {"stop_reason":"tool_use","content":[
              {"type":"thinking","thinking":"","signature":"abc"},
              {"type":"text","text":"Let me check."},
              {"type":"tool_use","id":"toolu_1","name":"count_users","input":{"role":"Admin"}}
            ]}
            """);
        var client = Create(Enabled(), handler);

        var result = await client.SendAsync("system", [], [], CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("tool_use", result.Value!.StopReason);
        Assert.Equal("Let me check.", result.Value.Text);
        Assert.Single(result.Value.ToolCalls);
        Assert.Equal("count_users", result.Value.ToolCalls[0].Name);
        Assert.Equal(3, result.Value.Content.GetArrayLength());
        Assert.Equal("test-key", handler.Request!.Headers.GetValues("x-api-key").Single());
    }
}
