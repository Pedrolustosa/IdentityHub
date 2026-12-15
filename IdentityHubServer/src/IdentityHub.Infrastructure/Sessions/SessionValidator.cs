using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Sessions;

public class SessionValidator(
    ISessionStateReader reader,
    SessionStateCache cache,
    IOptions<SessionValidationSettings> options,
    ILogger<SessionValidator> logger) : ISessionValidator
{
    public async Task<SessionValidationResult> ValidateAsync(
        string? userId, Guid? sessionId, int? tokenVersion, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return SessionValidationResult.Valid;
        }

        if (string.IsNullOrWhiteSpace(userId) || sessionId is not { } session || tokenVersion is not { } version)
        {
            return SessionValidationResult.TokenOutdated;
        }

        var key = cache.CreateKey(userId, session);
        var state = cache.Find(key);

        if (state is null || version > state.TokenVersion)
        {
            try
            {
                state = await reader.ReadAsync(userId, session, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError("SESSION_VALIDATION_FAILED exception={ExceptionType}", exception.GetType().Name);

                return SessionValidationResult.Unavailable;
            }

            cache.Store(key, state);
        }

        return Evaluate(state, version);
    }

    private static SessionValidationResult Evaluate(SessionState state, int tokenVersion)
    {
        if (!state.IsActive)
        {
            return SessionValidationResult.SessionRevoked;
        }

        if (state.TokenVersion != tokenVersion)
        {
            return SessionValidationResult.TokenOutdated;
        }

        return state.HasActiveSession ? SessionValidationResult.Valid : SessionValidationResult.SessionRevoked;
    }
}
