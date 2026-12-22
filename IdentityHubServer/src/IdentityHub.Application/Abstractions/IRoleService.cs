using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IRoleService
{
    Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken);
    Task<RoleDto?> FindRoleByIdAsync(string roleId, CancellationToken cancellationToken);
    Task<bool> RoleNameExistsAsync(string name, string? exceptRoleId, CancellationToken cancellationToken);
    Task<Result<RoleDto>> CreateRoleAsync(
        string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken);
    Task<Result<RoleDto>> UpdateRoleAsync(
        string roleId, string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken);
    Task SetRolePermissionsAsync(string roleId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken);
    Task<Result> DeleteRoleAsync(string roleId, CancellationToken cancellationToken);
}
