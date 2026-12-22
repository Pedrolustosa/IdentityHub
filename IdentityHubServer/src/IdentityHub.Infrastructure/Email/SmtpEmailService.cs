using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace IdentityHub.Infrastructure.Email;

public class SmtpEmailService(IOptions<AppSettings> app, IOptions<EmailSettings> settings) : IEmailService
{
    public Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken)
    {
        var link = EmailTemplates.BuildResetLink(app.Value.ClientBaseUrl, email, token);

        return SendAsync(email, EmailTemplates.PasswordReset(language, link), cancellationToken);
    }

    public Task SendEmailConfirmationAsync(
        string email, string userId, string token, string language, CancellationToken cancellationToken)
    {
        var link = EmailTemplates.BuildConfirmationLink(app.Value.ClientBaseUrl, userId, token);

        return SendAsync(email, EmailTemplates.EmailConfirmation(language, link), cancellationToken);
    }

    public Task SendRegistrationAttemptAsync(string email, string language, CancellationToken cancellationToken)
    {
        var link = EmailTemplates.BuildForgotPasswordLink(app.Value.ClientBaseUrl);

        return SendAsync(email, EmailTemplates.RegistrationAttempt(language, link), cancellationToken);
    }

    public Task SendTwoFactorResetAsync(string email, string language, CancellationToken cancellationToken)
    {
        var link = EmailTemplates.BuildLoginLink(app.Value.ClientBaseUrl);

        return SendAsync(email, EmailTemplates.TwoFactorReset(language, link), cancellationToken);
    }

    private async Task SendAsync(string email, EmailContent content, CancellationToken cancellationToken)
    {
        var options = settings.Value;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(options.FromName, options.FromAddress));
        message.To.Add(MailboxAddress.Parse(email));
        message.Subject = content.Subject;
        message.Body = new BodyBuilder { HtmlBody = content.Html, TextBody = content.Text }.ToMessageBody();

        using var client = new SmtpClient();

        await client.ConnectAsync(
            options.Host, options.Port, SmtpSecurityResolver.Resolve(options.Smtp.SecurityMode), cancellationToken);

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            if (!client.IsSecure)
            {
                throw new InvalidOperationException("SMTP credentials are only sent over an encrypted connection.");
            }

            await client.AuthenticateAsync(options.Username, options.Password, cancellationToken);
        }

        await client.SendAsync(new SendRequest(message), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
