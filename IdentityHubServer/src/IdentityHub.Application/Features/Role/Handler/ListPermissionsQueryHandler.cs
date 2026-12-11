using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Role.Handler;

public class ListPermissionsQueryHandler : IQueryHandler<ListPermissionsQuery, IReadOnlyList<PermissionGroupDto>>
{
    public Task<Result<IReadOnlyList<PermissionGroupDto>>> HandleAsync(
        ListPermissionsQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<PermissionGroupDto> groups = Permissions.Groups
            .Select(group => new PermissionGroupDto(
                group.Key, group.Value, group.Value.Where(Permissions.IsSensitive).ToList()))
            .ToList();

        return Task.FromResult(Result<IReadOnlyList<PermissionGroupDto>>.Success(groups));
    }
}
