using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IOidcKeyManager
{
    OidcKeysResponse GetKeys();
    Task<IOidcKeyRotation> BeginRotationAsync(CancellationToken cancellationToken);
}

public interface IOidcKeyRotation : IDisposable
{
    void Save();
    void Apply();
}
