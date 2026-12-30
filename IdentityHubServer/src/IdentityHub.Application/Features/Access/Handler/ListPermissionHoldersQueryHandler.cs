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
    public const string RoleSource = "Role";
    public const string TemporarySource = "Temporary";

    public async Task<Result<PagedResponse<PermissionHolderDto>>> HandleAsync(
        ListPermissionHoldersQuery query, CancellationToken cancellationToken)
    {
        var permission = query.Permission.Trim();

        if (!Permissions.IsKnown(permission))
        {
            return Result<PagedResponse<PermissionHolderDto>>.Failure(
                ErrorKind.Validation, "Unknown permission.", ErrorCodes.UnknownPermission);
        }

        if (query.Page is < 1 or > Paging.MaxPage || query.PageSize is < 1 or > MaxPageSize)
        {
            return Result<PagedResponse<PermissionHolderDto>>.Failure(ErrorKind.Validation, "Invalid page.", ErrorCodes.InvalidPage);
        }

        var roles = await reader.LoadRolesAsync(cancellationToken);
        var catalog = new AccessSnapshot(roles, []);
        var granting = catalog.Roles.Values
            .Where(role => AccessEvaluator.RoleGrants(catalog, role.Name, permission))
            .Select(role => role.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var candidates = await reader.ListPermissionCandidateIdsAsync(granting, cancellationToken);
        var users = await reader.LoadUsersAsync(candidates, cancellationToken);
        var snapshot = new AccessSnapshot(roles, users);

        var holders = users
            .Where(user => AccessEvaluator.Check(snapshot, user, permission).Allowed)
            .OrderBy(user => SearchText.Normalize(user.FullName), StringComparer.Ordinal)
            .ThenBy(user => user.Email, StringComparer.OrdinalIgnoreCase)
            .ThenBy(user => user.Id, StringComparer.Ordinal)
            .Select(user => ToHolder(snapshot, user, permission))
            .ToList();

        var totalCount = holders.Count;
        var totalPages = (int)Math.Ceiling(totalCount / (double)query.PageSize);
        var items = holders
            .Skip(Paging.Offset(query.Page, query.PageSize))
            .Take(query.PageSize)
            .ToList();

        return Result<PagedResponse<PermissionHolderDto>>.Success(
            new PagedResponse<PermissionHolderDto>(items, query.Page, query.PageSize, totalCount, totalPages));
    }

    private static PermissionHolderDto ToHolder(AccessSnapshot snapshot, AccessUser user, string permission)
    {
        var effective = AccessEvaluator.Effective(snapshot, user)
            .FirstOrDefault(item => string.Equals(item.Permission, permission, StringComparison.Ordinal));

        var roleSources = (effective?.Sources ?? [])
            .Select(role => new PermissionAccessSourceDto(RoleSource, role, null, null))
            .ToList();

        var temporarySources = (effective?.TemporarySources ?? [])
            .Select(grant => new PermissionAccessSourceDto(
                TemporarySource, grant.Role, grant.RequestId == default ? null : grant.RequestId, grant.ExpiresAt))
            .ToList();

        var viaRoles = roleSources
            .Select(source => source.RoleName!)
            .Concat(temporarySources.Select(source => source.RoleName!).Where(role => roleSources.All(item =>
                !string.Equals(item.RoleName, role, StringComparison.OrdinalIgnoreCase))))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PermissionHolderDto(
            user.Id,
            user.FullName,
            user.Email,
            viaRoles,
            user.IsActive,
            roleSources.Concat(temporarySources).ToList());
    }
}
