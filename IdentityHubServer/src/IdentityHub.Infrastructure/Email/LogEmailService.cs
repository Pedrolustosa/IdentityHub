using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Email;

public class LogEmailService(IOptions<AppSettings> app, ILogger<LogEmailService> logger) : IEmailService
{
    public Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken)
    {
        var link = EmailTemplates.BuildResetLink(app.Value.ClientBaseUrl, email, token);

        logger.LogInformation("Password reset link for {Email} ({Language}): {Link}", email, language, link);

        return Task.CompletedTask;
    }
}
