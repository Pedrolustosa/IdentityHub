namespace IdentityHub.Application.Abstractions;

public interface IOidcCookieValidator
{
    Task<bool> IsValidAsync(string userId, int tokenVersion, CancellationToken cancellationToken);
}
