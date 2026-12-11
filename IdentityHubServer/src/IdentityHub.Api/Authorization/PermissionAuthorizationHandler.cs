using IdentityHub.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;

namespace IdentityHub.Api.Authorization;

public class PermissionAuthorizationHandler(IPermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    public const string RoleClaimType = "role";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var roles = context.User.FindAll(RoleClaimType).Select(claim => claim.Value).ToList();

        if (await permissions.HasPermissionAsync(roles, requirement.Permission))
        {
            context.Succeed(requirement);
        }
    }
}
