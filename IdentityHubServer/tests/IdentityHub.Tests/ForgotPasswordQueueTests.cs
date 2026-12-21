using System.Net;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Tests;

public class ForgotPasswordQueueTests
{
    private static Task<HttpResponseMessage> ForgotAsync(HttpClient client, string email) =>
        ApiTestFactory.SendAsync(client, HttpMethod.Post, "/api/auth/forgot-password", new { email, language = "en" });

    private static ApiTestFactory CreateFactory(IEmailService transport, Action<IServiceCollection>? configure = null) =>
        new(configure: services =>
        {
            services.AddSingleton(transport);
            services.AddSingleton(new EmailDeliveryPolicy { Workers = 1, DrainTimeout = TimeSpan.FromMilliseconds(100) });
            configure?.Invoke(services);
        });

    [Fact]
    public async Task ForgotPassword_AnswersTheSameWithoutWaitingForABlockedTransport()
    {
        var transport = new BlockingEmailService();
        using var factory = CreateFactory(transport);
        using var client = factory.CreateHttpsClient();

        var existing = await ForgotAsync(client, TestSecrets.AdminEmail);
        var unknown = await ForgotAsync(client, "ghost@identityhub.test");

        Assert.Equal(HttpStatusCode.OK, existing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal(await existing.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        await transport.Started.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task FullQueue_IsLoggedWithoutChangingTheResponse()
    {
        var logs = new CapturingLoggerProvider();
        using var factory = CreateFactory(new BlockingEmailService(), services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            services.AddSingleton(provider => new EmailQueue(
                provider.GetRequiredService<ILogger<EmailQueue>>(), provider.GetRequiredService<IOperationsMetrics>(), 1));
        });
        using var client = factory.CreateHttpsClient();

        var bodies = new List<string>();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var response = await ForgotAsync(client, TestSecrets.AdminEmail);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(bodies.Distinct());
        Assert.Contains(logs.Logs, log => log.Message.StartsWith("EMAIL_QUEUE_FULL"));
    }
}
