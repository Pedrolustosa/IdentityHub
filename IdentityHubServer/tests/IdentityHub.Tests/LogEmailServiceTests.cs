using IdentityHub.Infrastructure.Email;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class LogEmailServiceTests
{
    private const string Token = "CfDJ8-reset-token-value";

    private static async Task<string> SendAsync(string environmentName)
    {
        var logger = new CapturingLogger();
        var service = new LogEmailService(
            Options.Create(new AppSettings { ClientBaseUrl = "https://app.identityhub.test" }),
            Mock.Of<IHostEnvironment>(item => item.EnvironmentName == environmentName),
            logger);

        await service.SendPasswordResetAsync("pedro@identityhub.test", Token, "en", CancellationToken.None);

        return Assert.Single(logger.Messages);
    }

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task OutsideDevelopment_WritesOnlySubjectAndMaskedRecipient(string environmentName)
    {
        var message = await SendAsync(environmentName);

        Assert.Contains("IdentityHub password reset", message);
        Assert.Contains("p***@identityhub.test", message);
        Assert.DoesNotContain("pedro@", message);
        Assert.DoesNotContain(Token, message);
        Assert.DoesNotContain("token=", message);
        Assert.DoesNotContain("https://", message);
    }

    [Fact]
    public async Task InDevelopment_WritesTheLink()
    {
        Assert.Contains(Token, await SendAsync("Development"));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task ConfirmationEmail_NeverWritesTheLinkOrTheToken(string environmentName)
    {
        var logger = new CapturingLogger();
        var service = new LogEmailService(
            Options.Create(new AppSettings { ClientBaseUrl = "https://app.identityhub.test" }),
            Mock.Of<IHostEnvironment>(item => item.EnvironmentName == environmentName),
            logger);

        await service.SendEmailConfirmationAsync("pedro@identityhub.test", "user-1", Token, "pt", CancellationToken.None);
        await service.SendRegistrationAttemptAsync("pedro@identityhub.test", "en", CancellationToken.None);

        Assert.Equal(2, logger.Messages.Count);
        Assert.All(logger.Messages, message =>
        {
            Assert.Contains("p***@identityhub.test", message);
            Assert.DoesNotContain("pedro@", message);
            Assert.DoesNotContain(Token, message);
            Assert.DoesNotContain("https://", message);
        });
    }

    [Fact]
    public void ConfirmationLink_CarriesTheTokenInTheFragment()
    {
        var link = EmailTemplates.BuildConfirmationLink("https://app.identityhub.test/", "user 1", "a+b/c=");

        Assert.Equal("https://app.identityhub.test/confirm-email#userId=user%201&token=a%2Bb%2Fc%3D", link);
        Assert.Empty(new Uri(link).Query);
    }

    private sealed class CapturingLogger : ILogger<LogEmailService>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
