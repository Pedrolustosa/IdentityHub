namespace IdentityHub.Application.Abstractions;

public interface IOidcSessionRevoker
{
    Task RevokeUserAsync(string userId, CancellationToken cancellationToken);

    Task RevokeAllUsersAsync(CancellationToken cancellationToken);
}
