using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Email;

public class LogEmailService(
    IOptions<AppSettings> app,
    IHostEnvironment environment,
    ILogger<LogEmailService> logger) : IEmailService
{
    public Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation(
                "Password reset token for {Recipient} ({Language}): {Token}", EmailMask.Mask(email), language, token);
        }
        else
        {
            var link = EmailTemplates.BuildResetLink(app.Value.ClientBaseUrl, email, token);
            LogNotSent(EmailTemplates.PasswordReset(language, link).Subject, email);
        }

        return Task.CompletedTask;
    }

    public Task SendEmailConfirmationAsync(
        string email, string userId, string token, string language, CancellationToken cancellationToken)
    {
        LogNotSent(EmailTemplates.EmailConfirmation(language, string.Empty).Subject, email);

        return Task.CompletedTask;
    }

    public Task SendRegistrationAttemptAsync(string email, string language, CancellationToken cancellationToken)
    {
        LogNotSent(EmailTemplates.RegistrationAttempt(language, string.Empty).Subject, email);

        return Task.CompletedTask;
    }

    public Task SendTwoFactorResetAsync(string email, string language, CancellationToken cancellationToken)
    {
        LogNotSent(EmailTemplates.TwoFactorReset(language, string.Empty).Subject, email);

        return Task.CompletedTask;
    }

    private void LogNotSent(string subject, string email)
    {
        logger.LogInformation(
            "Email \"{Subject}\" for {Recipient} was not sent: the Log provider only writes password reset links in Development.",
            subject,
            EmailMask.Mask(email));
    }
}
