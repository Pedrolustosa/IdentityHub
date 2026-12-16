using System.Net.Mail;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Health;

public class EmailHealthCheck(IOptions<EmailSettings> email, IHostEnvironment environment) : ReadinessCheck
{
    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        var settings = email.Value;
        var isComplete = environment.IsDevelopment()
            || (string.Equals(settings.Provider, "Smtp", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(settings.Host)
                && settings.Port is > 0 and <= 65535
                && MailAddress.TryCreate(settings.FromAddress, out _));

        return Task.FromResult(isComplete ? null : "The email provider configuration is incomplete.");
    }
}
