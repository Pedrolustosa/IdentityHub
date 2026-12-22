using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
    public async Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken)
    {
        var roles = await roleManager.Roles.AsNoTracking().OrderBy(role => role.Name).ToListAsync(cancellationToken);

        var userCounts = await context.UserRoles
            .GroupBy(userRole => userRole.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.RoleId, item => item.Count, cancellationToken);

        var permissions = await context.RolePermissions
            .AsNoTracking()
            .Select(item => new { item.RoleId, item.Permission })
            .ToListAsync(cancellationToken);

        return roles
            .Select(role => ToRoleDto(
                role,
                userCounts.GetValueOrDefault(role.Id),
                permissions.Where(item => item.RoleId == role.Id).Select(item => item.Permission)))
            .ToList();
    }

    public async Task<RoleDto?> FindRoleByIdAsync(string roleId, CancellationToken cancellationToken)
    {
        var role = await roleManager.Roles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == roleId, cancellationToken);

        if (role is null)
        {
            return null;
        }

        var userCount = await context.UserRoles.CountAsync(userRole => userRole.RoleId == role.Id, cancellationToken);
        var permissions = await context.RolePermissions
            .Where(item => item.RoleId == role.Id)
            .Select(item => item.Permission)
            .ToListAsync(cancellationToken);

        return ToRoleDto(role, userCount, permissions);
    }

    public Task<bool> RoleNameExistsAsync(string name, string? exceptRoleId, CancellationToken cancellationToken)
    {
        var normalized = roleManager.NormalizeKey(name.Trim());

        return roleManager.Roles.AnyAsync(
            role => role.NormalizedName == normalized && (exceptRoleId == null || role.Id != exceptRoleId),
            cancellationToken);
    }

    public async Task<Result<RoleDto>> CreateRoleAsync(
        string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken)
    {
        var role = new ApplicationRole(name)
        {
            Description = description,
            IsSystem = false,
            IsRequestable = isRequestable,
            MaxGrantHours = maxGrantHours
        };
        var created = await roleManager.CreateAsync(role);

        return created.Succeeded
            ? Result<RoleDto>.Success(ToRoleDto(role, 0, []))
            : Result<RoleDto>.Failure(ErrorKind.Validation, JoinErrors(created), CodeOf(created, ErrorCodes.RoleUpdateRejected));
    }

    public async Task<Result<RoleDto>> UpdateRoleAsync(
        string roleId, string name, string? description, bool isRequestable, int? maxGrantHours,
        CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(roleId);

        if (role is null)
        {
            return Result<RoleDto>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        role.Name = name;
        role.Description = description;
        role.IsRequestable = isRequestable;
        role.MaxGrantHours = maxGrantHours;

        var updated = await roleManager.UpdateAsync(role);

        if (!updated.Succeeded)
        {
            return Result<RoleDto>.Failure(ErrorKind.Validation, JoinErrors(updated), CodeOf(updated, ErrorCodes.RoleUpdateRejected));
        }

        var dto = await FindRoleByIdAsync(role.Id, cancellationToken);

        return Result<RoleDto>.Success(dto!);
    }

    public async Task SetRolePermissionsAsync(
        string roleId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken)
    {
        var current = await context.RolePermissions.Where(item => item.RoleId == roleId).ToListAsync(cancellationToken);

        context.RolePermissions.RemoveRange(current.Where(item => !permissions.Contains(item.Permission)));
        context.RolePermissions.AddRange(permissions
            .Where(permission => current.All(item => item.Permission != permission))
            .Select(permission => new RolePermission { RoleId = roleId, Permission = permission }));

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> DeleteRoleAsync(string roleId, CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(roleId);

        if (role is null)
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        var deleted = await roleManager.DeleteAsync(role);

        return deleted.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(deleted), ErrorCodes.RoleUpdateRejected);
    }

    private RoleDto ToRoleDto(ApplicationRole role, int userCount, IEnumerable<string> permissions)
    {
        var isAdmin = string.Equals(role.Name, Roles.Admin, StringComparison.OrdinalIgnoreCase);
        var granted = isAdmin ? Permissions.All : Permissions.All.Where(permissions.Contains).ToList();
        var canBeRequestable = isAdmin ? accessRequestOptions.Value.AllowAdminRole : !role.IsSystem;

        return new RoleDto(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystem,
            userCount,
            granted,
            role.IsRequestable,
            role.MaxGrantHours,
            canBeRequestable);
    }
}
