namespace IdentityHub.Application.Abstractions;

public interface IEmailService
{
    Task SendPasswordResetAsync(string email, string token, string language, CancellationToken cancellationToken);
}
