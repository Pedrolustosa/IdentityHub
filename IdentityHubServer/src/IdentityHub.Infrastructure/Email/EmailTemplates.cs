using System.Net;

namespace IdentityHub.Infrastructure.Email;

public record EmailContent(string Subject, string Html, string Text);

public static class EmailTemplates
{
    public static string BuildResetLink(string clientBaseUrl, string email, string token)
    {
        return $"{clientBaseUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
    }

    public static EmailContent PasswordReset(string language, string link)
    {
        var texts = language == "pt"
            ? new
            {
                Subject = "Redefinição de senha do IdentityHub",
                Greeting = "Olá,",
                Intro = "Recebemos uma solicitação para redefinir a senha da sua conta IdentityHub.",
                Button = "Redefinir senha",
                Fallback = "Se o botão não funcionar, copie e cole este link no navegador:",
                Expiry = "Este link expira em 1 hora.",
                Ignore = "Se você não solicitou a redefinição, ignore este e-mail. Sua senha continuará a mesma."
            }
            : new
            {
                Subject = "IdentityHub password reset",
                Greeting = "Hello,",
                Intro = "We received a request to reset the password of your IdentityHub account.",
                Button = "Reset password",
                Fallback = "If the button does not work, copy and paste this link into your browser:",
                Expiry = "This link expires in 1 hour.",
                Ignore = "If you did not request a password reset, ignore this email. Your password will stay the same."
            };

        var href = WebUtility.HtmlEncode(link);

        var html = $"""
            <div style="font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#0f172a;max-width:520px;">
              <p>{texts.Greeting}</p>
              <p>{texts.Intro}</p>
              <p style="margin:24px 0;">
                <a href="{href}" style="background:#4f46e5;color:#ffffff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:bold;">{texts.Button}</a>
              </p>
              <p>{texts.Fallback}<br /><a href="{href}">{href}</a></p>
              <p><strong>{texts.Expiry}</strong></p>
              <p style="color:#64748b;">{texts.Ignore}</p>
            </div>
            """;

        var text = $"""
            {texts.Greeting}

            {texts.Intro}

            {texts.Button}: {link}

            {texts.Expiry}

            {texts.Ignore}
            """;

        return new EmailContent(texts.Subject, html, text);
    }
}
