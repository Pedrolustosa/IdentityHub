using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using IdentityHub.Infrastructure.Telemetry;
using IdentityHub.Infrastructure.Backup;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;

namespace IdentityHub.Tests;

public sealed class EmailDispatchTests : IDisposable
{
    private readonly MetricCollector telemetry = new();
    private const string Token = "CfDJ8-confirmation-token-value";
    private const string Recipient = "pedro@identityhub.test";

    private readonly CapturingLoggerProvider logs = new();
    private readonly ILoggerFactory loggerFactory;

    public EmailDispatchTests() => loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(logs));

    private (EmailQueue Queue, EmailDispatchService Service) Create(
        IEmailService transport, EmailDeliveryPolicy? policy = null, int capacity = EmailQueue.DefaultCapacity)
    {
        var provider = new ServiceCollection().AddSingleton(transport).BuildServiceProvider();
        var queue = new EmailQueue(loggerFactory.CreateLogger<EmailQueue>(), telemetry.Metrics, capacity);
        var service = new EmailDispatchService(
            queue,
            provider.GetRequiredService<IServiceScopeFactory>(),
            policy ?? new EmailDeliveryPolicy { Delay = (_, _) => Task.CompletedTask },
            telemetry.Metrics,
            loggerFactory.CreateLogger<EmailDispatchService>());

        return (queue, service);
    }

    private static EmailMessage Confirmation() => EmailMessage.EmailConfirmation(Recipient, "user-1", Token, "en");

    private IReadOnlyList<string> Messages(string prefix) =>
        logs.Logs.Select(log => log.Message).Where(message => message.StartsWith(prefix)).ToList();

    [Fact]
    public async Task Enqueue_ReturnsAtOnceWhileTheTransportNeverFinishes()
    {
        var transport = new BlockingEmailService();
        var (queue, service) = Create(transport, new EmailDeliveryPolicy { DrainTimeout = TimeSpan.FromMilliseconds(50) });
        await service.StartAsync(CancellationToken.None);

        queue.Enqueue(Confirmation());
        await transport.Started.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(transport.Started.IsFaulted);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task FailedDelivery_IsRetriedWithGrowingWaitsAndLoggedWithoutSecrets()
    {
        var waits = new List<TimeSpan>();
        var transport = new ScriptedEmailService((_, _) => throw new IOException("smtp down for " + Recipient + Token));
        var (queue, service) = Create(transport, new EmailDeliveryPolicy
        {
            Delay = (wait, _) =>
            {
                waits.Add(wait);
                return Task.CompletedTask;
            }
        });
        await service.StartAsync(CancellationToken.None);

        queue.Enqueue(Confirmation());
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(4, transport.Calls);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30)], waits);
        var failure = Assert.Single(Messages("EMAIL_DELIVERY_FAILED"));
        Assert.Equal("EMAIL_DELIVERY_FAILED kind=confirmation recipient=p***@identityhub.test exception=IOException", failure);
        telemetry.Single(MetricNames.EmailDeliveryFailures);
        Assert.DoesNotContain(logs.Logs, log => log.Message.Contains(Token) || log.Message.Contains(Recipient));
    }

    [Fact]
    public async Task DeliveryThatRecovers_IsNotReportedAsFailed()
    {
        var transport = new ScriptedEmailService((call, _) =>
            call < 3 ? throw new IOException("temporary") : Task.CompletedTask);
        var (queue, service) = Create(transport);
        await service.StartAsync(CancellationToken.None);

        queue.Enqueue(Confirmation());
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(3, transport.Calls);
        Assert.Single(transport.Sent);
        Assert.Empty(Messages("EMAIL_DELIVERY_FAILED"));
        Assert.Empty(telemetry.Of(MetricNames.EmailDeliveryFailures));
    }

    [Fact]
    public void FullQueue_DropsTheMessageWithAStableLog()
    {
        var (queue, _) = Create(new BlockingEmailService(), capacity: 1);

        queue.Enqueue(Confirmation());
        queue.Enqueue(EmailMessage.PasswordReset(Recipient, Token, "en"));

        Assert.Equal(["EMAIL_QUEUE_FULL kind=reset capacity=1"], Messages("EMAIL_QUEUE_FULL"));
        telemetry.Single(MetricNames.EmailQueueFull);
        Assert.DoesNotContain(logs.Logs, log => log.Message.Contains(Token) || log.Message.Contains(Recipient));
    }

    [Fact]
    public async Task Stop_DeliversWhatIsStillQueued()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new ScriptedEmailService((_, _) => release.Task);
        var (queue, service) = Create(transport, new EmailDeliveryPolicy { Workers = 1 });
        await service.StartAsync(CancellationToken.None);

        for (var index = 0; index < 3; index++)
        {
            queue.Enqueue(EmailMessage.RegistrationAttempt($"user{index}@identityhub.test", "en"));
        }

        var stopping = service.StopAsync(CancellationToken.None);
        release.SetResult();
        await stopping;

        Assert.Equal(3, transport.Sent.Count);
        Assert.Empty(Messages("EMAIL_DELIVERY_FAILED"));
    }

    [Fact]
    public async Task Stop_AfterTheDrainTimeout_ReportsWhatWasLost()
    {
        var (queue, service) = Create(
            new BlockingEmailService(),
            new EmailDeliveryPolicy { Workers = 1, DrainTimeout = TimeSpan.FromMilliseconds(50) });
        await service.StartAsync(CancellationToken.None);

        queue.Enqueue(Confirmation());
        queue.Enqueue(EmailMessage.PasswordReset("other@identityhub.test", Token, "pt"));
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(2, Messages("EMAIL_DELIVERY_FAILED").Count);
        Assert.Equal(2, telemetry.Of(MetricNames.EmailDeliveryFailures).Count);
        Assert.All(Messages("EMAIL_DELIVERY_FAILED"), message => Assert.EndsWith("exception=OperationCanceledException", message));
    }

    [Fact]
    public void Message_ToStringHidesTheTokenAndTheAddress()
    {
        var text = Confirmation().ToString();

        Assert.DoesNotContain(Token, text);
        Assert.DoesNotContain(Recipient, text);
        Assert.Contains("p***@identityhub.test", text);
    }

    [Fact]
    public void Message_LogNameIsAFixedLabelPerKind()
    {
        Assert.Equal(
            ["reset", "confirmation", "registration-notice", "two-factor-reset-notice"],
            Enum.GetValues<EmailKind>().Select(kind => new EmailMessage(kind, Recipient, "en").LogName));
    }

    [Fact]
    public void QueueLengthGauge_ReportsTheMessagesWaiting()
    {
        var (queue, _) = Create(new BlockingEmailService(), capacity: 5);
        var time = new ManualTimeProvider(new DateTime(2026, 3, 1, 10, 0, 0));
        _ = new IdentityHubGauges(
            telemetry.Factory, queue, new BackupState(), Options.Create(new BackupSettings()), time);

        queue.Enqueue(Confirmation());
        queue.Enqueue(Confirmation());
        telemetry.ObserveGauges();

        Assert.Equal(2, telemetry.Single(MetricNames.EmailQueueLength).Value);
        Assert.Empty(telemetry.Of(MetricNames.BackupLastSuccessAge));
    }

    public void Dispose()
    {
        loggerFactory.Dispose();
        logs.Dispose();
        telemetry.Dispose();
    }
}
