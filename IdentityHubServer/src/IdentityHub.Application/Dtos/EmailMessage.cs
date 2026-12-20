using IdentityHub.Application.Common;

namespace IdentityHub.Application.Dtos;

public enum EmailKind
{
    PasswordReset,
    EmailConfirmation,
    RegistrationAttempt
}

public sealed record EmailMessage(EmailKind Kind, string To, string Language, string? UserId = null, string? Token = null)
{
    public static EmailMessage PasswordReset(string to, string token, string language) =>
        new(EmailKind.PasswordReset, to, language, null, token);

    public static EmailMessage EmailConfirmation(string to, string userId, string token, string language) =>
        new(EmailKind.EmailConfirmation, to, language, userId, token);

    public static EmailMessage RegistrationAttempt(string to, string language) =>
        new(EmailKind.RegistrationAttempt, to, language);

    public string LogName => Kind switch
    {
        EmailKind.PasswordReset => "reset",
        EmailKind.EmailConfirmation => "confirmation",
        EmailKind.RegistrationAttempt => "registration-notice",
        _ => "unknown"
    };

    public override string ToString() => $"{LogName} email for {EmailMask.Mask(To)}";
}
