using IdentityHub.Application.Abstractions;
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
        var link = EmailTemplates.BuildResetLink(app.Value.ClientBaseUrl, email, token);

        if (environment.IsDevelopment())
        {
            logger.LogInformation("Password reset link for {Email} ({Language}): {Link}", email, language, link);
        }
        else
        {
            logger.LogInformation(
                "Email \"{Subject}\" for {Recipient} was not sent: the Log provider only writes links in Development.",
                EmailTemplates.PasswordReset(language, link).Subject,
                EmailMask.Mask(email));
        }

        return Task.CompletedTask;
    }
}
