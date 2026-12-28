namespace IdentityHub.Application.Abstractions;

public interface IOidcCookieValidator
{
    Task<bool> IsValidAsync(string userId, Guid sessionId, int tokenVersion, CancellationToken cancellationToken);
}
