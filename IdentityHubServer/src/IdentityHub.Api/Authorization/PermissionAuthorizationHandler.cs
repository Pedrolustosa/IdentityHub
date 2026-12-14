using IdentityHub.Application.Abstractions;
using Microsoft.AspNetCore.Authorization;

namespace IdentityHub.Api.Authorization;

public class PermissionAuthorizationHandler(IPermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    public const string RoleClaimType = "role";
    public const string SubjectClaimType = "sub";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var roles = context.User.FindAll(RoleClaimType).Select(claim => claim.Value).ToList();
        var userId = context.User.FindFirst(SubjectClaimType)?.Value ?? string.Empty;

        if (await permissions.HasUserPermissionAsync(userId, roles, requirement.Permission))
        {
            context.Succeed(requirement);
        }
    }
}
