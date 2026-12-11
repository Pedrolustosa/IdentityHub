using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Role.Handler;

public class GetMyPermissionsQueryHandler(IPermissionService permissions)
    : IQueryHandler<GetMyPermissionsQuery, PermissionsResponse>
{
    public async Task<Result<PermissionsResponse>> HandleAsync(GetMyPermissionsQuery query, CancellationToken cancellationToken)
    {
        var granted = await permissions.GetPermissionsAsync(query.Roles, cancellationToken);

        return Result<PermissionsResponse>.Success(new PermissionsResponse(RoleRules.ContainsAdmin(query.Roles), granted));
    }
}
