using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[HasPermission(Permissions.RolesRead, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/permissions")]
public class PermissionsController(
    IQueryHandler<ListPermissionsQuery, IReadOnlyList<PermissionGroupDto>> listPermissions) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("List all permissions by group")]
    [ProducesResponseType<IReadOnlyList<PermissionGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await listPermissions.HandleAsync(new ListPermissionsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
