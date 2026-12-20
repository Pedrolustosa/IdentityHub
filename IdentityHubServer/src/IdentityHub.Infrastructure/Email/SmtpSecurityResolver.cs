using IdentityHub.Infrastructure.Settings;
using MailKit.Security;

namespace IdentityHub.Infrastructure.Email;

public static class SmtpSecurityResolver
{
    public static SecureSocketOptions Resolve(SmtpSecurityMode mode) => mode switch
    {
        SmtpSecurityMode.StartTls => SecureSocketOptions.StartTls,
        SmtpSecurityMode.SslOnConnect => SecureSocketOptions.SslOnConnect,
        SmtpSecurityMode.None => SecureSocketOptions.None,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown SMTP security mode.")
    };

    public static bool IsPortMismatch(SmtpSecurityMode mode, int port) =>
        (mode == SmtpSecurityMode.StartTls && port == 465)
        || (mode == SmtpSecurityMode.SslOnConnect && port is 587 or 25);
}
