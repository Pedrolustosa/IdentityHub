using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Email;

public sealed class EmailDispatchService(
    EmailQueue queue,
    IServiceScopeFactory scopes,
    EmailDeliveryPolicy policy,
    IOperationsMetrics metrics,
    ILogger<EmailDispatchService> logger) : BackgroundService
{
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        queue.Close();

        if (ExecuteTask is { } running)
        {
            try
            {
                await running.WaitAsync(policy.DrainTimeout, cancellationToken);
            }
            catch (TimeoutException)
            {
            }
            catch (OperationCanceledException)
            {
            }
        }

        await base.StopAsync(cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, Math.Max(policy.Workers, 1)).Select(_ => ConsumeAsync(stoppingToken)));

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in queue.Reader.ReadAllAsync(stoppingToken))
            {
                await DeliverAsync(message, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }

        while (queue.Reader.TryRead(out var pending))
        {
            ReportFailure(pending, nameof(OperationCanceledException));
        }
    }

    private async Task DeliverAsync(EmailMessage message, CancellationToken stoppingToken)
    {
        using var activity = IdentityHubTelemetry.StartActivity(SpanNames.EmailSend);
        activity?.SetTag(SpanNames.EmailKindTag, message.LogName);

        for (var attempt = 0; ; attempt++)
        {
            activity?.SetTag(SpanNames.EmailAttemptsTag, attempt + 1);

            try
            {
                await SendAsync(message, stoppingToken);
                activity.SetOk();
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                ReportFailure(message, nameof(OperationCanceledException));
                activity.SetFailed(typeof(OperationCanceledException).FullName!);
                return;
            }
            catch (Exception exception)
            {
                if (attempt >= policy.RetryDelays.Count)
                {
                    ReportFailure(message, exception.GetType().Name);
                    activity.RecordFailure(exception);
                    return;
                }
            }

            try
            {
                await policy.Delay(policy.RetryDelays[attempt], stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                ReportFailure(message, nameof(OperationCanceledException));
                activity.SetFailed(typeof(OperationCanceledException).FullName!);
                return;
            }
        }
    }

    private async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var transport = scope.ServiceProvider.GetRequiredService<IEmailService>();

        await (message.Kind switch
        {
            EmailKind.PasswordReset => transport.SendPasswordResetAsync(
                message.To, message.Token!, message.Language, cancellationToken),
            EmailKind.EmailConfirmation => transport.SendEmailConfirmationAsync(
                message.To, message.UserId!, message.Token!, message.Language, cancellationToken),
            EmailKind.RegistrationAttempt => transport.SendRegistrationAttemptAsync(
                message.To, message.Language, cancellationToken),
            EmailKind.TwoFactorReset => transport.SendTwoFactorResetAsync(
                message.To, message.Language, cancellationToken),
            _ => throw new InvalidOperationException("Unknown email kind.")
        });
    }

    private void ReportFailure(EmailMessage message, string exceptionType)
    {
        logger.LogError(
            "EMAIL_DELIVERY_FAILED kind={EmailKind} recipient={Recipient} exception={ExceptionType}",
            message.LogName,
            EmailMask.Mask(message.To),
            exceptionType);
        metrics.EmailDeliveryFailed();
    }
}
