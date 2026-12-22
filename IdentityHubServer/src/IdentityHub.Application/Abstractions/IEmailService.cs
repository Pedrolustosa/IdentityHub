namespace IdentityHub.Application.Abstractions;

public interface IEmailService
{
    Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken);

    Task SendEmailConfirmationAsync(
        string email, string userId, string token, string language, CancellationToken cancellationToken);

    Task SendRegistrationAttemptAsync(string email, string language, CancellationToken cancellationToken);

    Task SendTwoFactorResetAsync(string email, string language, CancellationToken cancellationToken);
}
