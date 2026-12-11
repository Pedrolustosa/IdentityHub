using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Access.Handler;

public class ListPermissionHoldersQueryHandler(IAccessSnapshotReader reader)
    : IQueryHandler<ListPermissionHoldersQuery, PagedResponse<PermissionHolderDto>>
{
    public const int MaxPageSize = 100;

    public async Task<Result<PagedResponse<PermissionHolderDto>>> HandleAsync(
        ListPermissionHoldersQuery query, CancellationToken cancellationToken)
    {
        var permission = query.Permission.Trim();

        if (!Permissions.IsKnown(permission))
        {
            return Result<PagedResponse<PermissionHolderDto>>.Failure(
                ErrorKind.Validation, "Unknown permission.", ErrorCodes.UnknownPermission);
        }

        if (query.Page < 1 || query.PageSize is < 1 or > MaxPageSize)
        {
            return Result<PagedResponse<PermissionHolderDto>>.Failure(ErrorKind.Validation, "Invalid page.");
        }

        var snapshot = new AccessSnapshot(await reader.LoadRolesAsync(cancellationToken), []);
        var granting = snapshot.Roles.Values
            .Where(role => AccessEvaluator.RoleGrants(snapshot, role.Name, permission))
            .Select(role => role.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var page = await reader.ListUsersInRolesAsync(granting, query.Page, query.PageSize, cancellationToken);

        var items = page.Items
            .Select(user => new PermissionHolderDto(
                user.Id,
                user.FullName,
                user.Email,
                AccessEvaluator.OrderedRoles(user).Where(granting.Contains).ToList(),
                user.IsActive))
            .ToList();

        return Result<PagedResponse<PermissionHolderDto>>.Success(
            new PagedResponse<PermissionHolderDto>(items, page.Page, page.PageSize, page.TotalCount, page.TotalPages));
    }
}
