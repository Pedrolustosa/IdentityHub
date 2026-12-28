namespace IdentityHub.Application.Abstractions;

public interface IAccessRequestLock
{
    Task<IDisposable> AcquireAsync(string requesterId, CancellationToken cancellationToken);
}
