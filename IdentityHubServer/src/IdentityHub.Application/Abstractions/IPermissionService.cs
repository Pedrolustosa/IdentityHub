namespace IdentityHub.Application.Abstractions;

public interface IPermissionService
{
    Task<IReadOnlyList<string>> GetPermissionsAsync(IEnumerable<string> roleNames, CancellationToken cancellationToken = default);
    Task<bool> HasPermissionAsync(IEnumerable<string> roleNames, string permission, CancellationToken cancellationToken = default);
    void Invalidate();
}
