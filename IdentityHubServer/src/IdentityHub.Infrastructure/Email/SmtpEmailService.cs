using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace IdentityHub.Infrastructure.Email;

public class SmtpEmailService(
    IOptions<AppSettings> app,
    IOptions<EmailSettings> settings,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    public async Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken)
    {
        var options = settings.Value;
        var link = EmailTemplates.BuildResetLink(app.Value.ClientBaseUrl, email, token);
        var content = EmailTemplates.PasswordReset(language, link);

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = content.Subject;
        message.Body = new BodyBuilder { HtmlBody = content.Html, TextBody = content.Text }.ToMessageBody();

        try
        {
            using var client = new SmtpClient();

            await client.ConnectAsync(
                options.Host,
                options.Port,
                options.UseSsl ? SecureSocketOptions.Auto : SecureSocketOptions.None,
                cancellationToken);

            if (!string.IsNullOrWhiteSpace(options.Username))
            {
                await client.AuthenticateAsync(options.Username, options.Password, cancellationToken);
            }

            await client.SendAsync(new SendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                "Failed to send password reset email to {Recipient}: {ErrorType} {SmtpStatus}",
                EmailMask.Mask(email),
                exception.GetType().Name,
                (exception as SmtpCommandException)?.StatusCode);
        }
    }
}
