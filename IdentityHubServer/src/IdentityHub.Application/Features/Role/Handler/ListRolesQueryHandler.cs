using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Query;

namespace IdentityHub.Application.Features.Role.Handler;

public class ListRolesQueryHandler(IRoleService roleService) : IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> HandleAsync(ListRolesQuery query, CancellationToken cancellationToken)
    {
        var roles = await roleService.ListRolesAsync(cancellationToken);
        return Result<IReadOnlyList<RoleDto>>.Success(roles);
    }
}
