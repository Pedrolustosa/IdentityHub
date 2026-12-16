namespace IdentityHub.Application.Abstractions;

public interface ITokenVersionService
{
    Task IncrementForUserAsync(string userId, CancellationToken cancellationToken);
    Task IncrementForAllAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> IncrementForRoleAsync(string roleId, CancellationToken cancellationToken);
}
