namespace IdentityHub.Application.Abstractions;

public interface IFileStorage
{
    Task SaveAsync(string fileName, Stream content, CancellationToken cancellationToken);
    Task<Stream?> OpenReadAsync(string fileName, CancellationToken cancellationToken);
    Task DeleteAsync(string fileName, CancellationToken cancellationToken);
}
