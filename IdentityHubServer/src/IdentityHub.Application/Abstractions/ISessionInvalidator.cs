namespace IdentityHub.Application.Abstractions;

public interface ISessionInvalidator
{
    void InvalidateSession(Guid sessionId);
    void InvalidateUser(string userId);
    void InvalidateAll();
}
