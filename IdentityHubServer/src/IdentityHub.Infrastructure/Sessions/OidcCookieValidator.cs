using IdentityHub.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Sessions;

public class OidcCookieValidator(ISessionStateReader reader, ILogger<OidcCookieValidator> logger) : IOidcCookieValidator
{
    public async Task<bool> IsValidAsync(
        string userId, Guid sessionId, int tokenVersion, CancellationToken cancellationToken)
    {
        try
        {
            var state = await reader.ReadAsync(userId, sessionId, cancellationToken);

            return state is { IsActive: true, HasActiveSession: true } && state.TokenVersion == tokenVersion;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("OIDC_COOKIE_VALIDATION_FAILED exception={ExceptionType}", exception.GetType().Name);

            return false;
        }
    }
}
