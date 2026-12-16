using IdentityHub.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Sessions;

public class OidcCookieValidator(
    IUserSecurityStateReader reader,
    SessionStateCache cache,
    ILogger<OidcCookieValidator> logger) : IOidcCookieValidator
{
    public async Task<bool> IsValidAsync(string userId, int tokenVersion, CancellationToken cancellationToken)
    {
        var key = cache.CreateUserKey(userId);
        var state = cache.FindUser(key);

        if (state is null || tokenVersion > state.TokenVersion)
        {
            try
            {
                state = await reader.ReadAsync(userId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError("OIDC_COOKIE_VALIDATION_FAILED exception={ExceptionType}", exception.GetType().Name);

                return false;
            }

            cache.StoreUser(key, state);
        }

        return state.IsActive && state.TokenVersion == tokenVersion;
    }
}
