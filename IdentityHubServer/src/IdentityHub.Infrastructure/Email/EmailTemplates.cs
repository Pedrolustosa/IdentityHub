using System.Net;

namespace IdentityHub.Infrastructure.Email;

public record EmailContent(string Subject, string Html, string Text);

public static class EmailTemplates
{
    public static string BuildResetLink(string clientBaseUrl, string email, string token)
    {
        return $"{clientBaseUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
    }

    public static string BuildConfirmationLink(string clientBaseUrl, string userId, string token)
    {
        return $"{clientBaseUrl.TrimEnd('/')}/confirm-email#userId={Uri.EscapeDataString(userId)}&token={Uri.EscapeDataString(token)}";
    }

    public static string BuildForgotPasswordLink(string clientBaseUrl)
    {
        return $"{clientBaseUrl.TrimEnd('/')}/forgot-password";
    }

    public static string BuildLoginLink(string clientBaseUrl)
    {
        return $"{clientBaseUrl.TrimEnd('/')}/login";
    }

    public static EmailContent EmailConfirmation(string language, string link)
    {
        var texts = language == "pt"
            ? new
            {
                Subject = "Confirme o seu e-mail no IdentityHub",
                Greeting = "Olá,",
                Intro = "Recebemos um cadastro no IdentityHub com este e-mail. Confirme o endereço para ativar a conta.",
                Button = "Confirmar e-mail",
                Fallback = "Se o botão não funcionar, copie e cole este link no navegador:",
                Expiry = "Este link expira em 1 hora.",
                Ignore = "Se você não fez este cadastro, ignore este e-mail. Nenhuma conta será ativada."
            }
            : new
            {
                Subject = "Confirm your IdentityHub email",
                Greeting = "Hello,",
                Intro = "We received an IdentityHub registration with this email. Confirm the address to activate the account.",
                Button = "Confirm email",
                Fallback = "If the button does not work, copy and paste this link into your browser:",
                Expiry = "This link expires in 1 hour.",
                Ignore = "If you did not register, ignore this email. No account will be activated."
            };

        return Render(texts.Subject, texts.Greeting, texts.Intro, texts.Button, texts.Fallback, texts.Expiry, texts.Ignore, link);
    }

    public static EmailContent RegistrationAttempt(string language, string forgotPasswordLink)
    {
        var texts = language == "pt"
            ? new
            {
                Subject = "Tentativa de cadastro no IdentityHub",
                Greeting = "Olá,",
                Intro = "Alguém tentou criar uma conta no IdentityHub com este e-mail, mas ele já está cadastrado.",
                Button = "Recuperar senha",
                Fallback = "Se foi você e não lembra a senha, use a recuperação de senha:",
                Expiry = "Nenhuma alteração foi feita na sua conta.",
                Ignore = "Se não foi você, ignore este e-mail."
            }
            : new
            {
                Subject = "IdentityHub registration attempt",
                Greeting = "Hello,",
                Intro = "Someone tried to create an IdentityHub account with this email, but it is already registered.",
                Button = "Reset password",
                Fallback = "If it was you and you do not remember the password, use password recovery:",
                Expiry = "No change was made to your account.",
                Ignore = "If it was not you, ignore this email."
            };

        return Render(
            texts.Subject, texts.Greeting, texts.Intro, texts.Button, texts.Fallback, texts.Expiry, texts.Ignore,
            forgotPasswordLink);
    }

    public static EmailContent TwoFactorReset(string language, string loginLink)
    {
        var texts = language == "pt"
            ? new
            {
                Subject = "Verificação em duas etapas redefinida no IdentityHub",
                Greeting = "Olá,",
                Intro = "Um administrador redefiniu a verificação em duas etapas da sua conta IdentityHub. Suas sessões foram encerradas e suas chaves de API foram revogadas.",
                Button = "Entrar",
                Fallback = "Entre com sua senha e ative a verificação em duas etapas de novo no seu perfil:",
                Expiry = "Os códigos de recuperação anteriores não valem mais.",
                Ignore = "Se você não pediu essa redefinição, fale com o administrador da sua organização."
            }
            : new
            {
                Subject = "IdentityHub two-factor authentication reset",
                Greeting = "Hello,",
                Intro = "An administrator reset the two-factor authentication of your IdentityHub account. Your sessions were ended and your API keys were revoked.",
                Button = "Sign in",
                Fallback = "Sign in with your password and turn two-factor authentication on again in your profile:",
                Expiry = "Your previous recovery codes no longer work.",
                Ignore = "If you did not ask for this reset, contact the administrator of your organization."
            };

        return Render(
            texts.Subject, texts.Greeting, texts.Intro, texts.Button, texts.Fallback, texts.Expiry, texts.Ignore, loginLink);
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

        return Render(texts.Subject, texts.Greeting, texts.Intro, texts.Button, texts.Fallback, texts.Expiry, texts.Ignore, link);
    }

    private static EmailContent Render(
        string subject, string greeting, string intro, string button, string fallback, string expiry, string ignore,
        string link)
    {
        var href = WebUtility.HtmlEncode(link);

        var html = $"""
            <div style="font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#0f172a;max-width:520px;">
              <p>{greeting}</p>
              <p>{intro}</p>
              <p style="margin:24px 0;">
                <a href="{href}" style="background:#4f46e5;color:#ffffff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:bold;">{button}</a>
              </p>
              <p>{fallback}<br /><a href="{href}">{href}</a></p>
              <p><strong>{expiry}</strong></p>
              <p style="color:#64748b;">{ignore}</p>
            </div>
            """;

        var text = $"""
            {greeting}

            {intro}

            {button}: {link}

            {expiry}

            {ignore}
            """;

        return new EmailContent(subject, html, text);
    }
}
