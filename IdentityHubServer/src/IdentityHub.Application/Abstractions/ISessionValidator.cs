namespace IdentityHub.Application.Abstractions;

public enum SessionValidationResult
{
    Valid,
    SessionRevoked,
    TokenOutdated,
    Unavailable
}

public interface ISessionValidator
{
    Task<SessionValidationResult> ValidateAsync(
        string? userId, Guid? sessionId, int? tokenVersion, CancellationToken cancellationToken);
}
