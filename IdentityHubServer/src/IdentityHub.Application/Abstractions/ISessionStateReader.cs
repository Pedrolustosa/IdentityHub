namespace IdentityHub.Application.Abstractions;

public record SessionState(bool IsActive, int TokenVersion, bool HasActiveSession);

public interface ISessionStateReader
{
    Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken);
}
