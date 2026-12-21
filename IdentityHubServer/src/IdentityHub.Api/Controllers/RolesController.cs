using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/roles")]
public class RolesController(
    IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>> listRoles,
    ICommandHandler<CreateRoleCommand, RoleDto> createRole,
    ICommandHandler<UpdateRoleCommand, RoleDto> updateRole,
    ICommandHandler<SetRolePermissionsCommand, RoleDto> setRolePermissions,
    ICommandHandler<DeleteRoleCommand, Unit> deleteRole) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.RolesRead)]
    [EndpointSummary("List roles")]
    [ProducesResponseType<IReadOnlyList<RoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await listRoles.HandleAsync(new ListRolesQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost]
    [HasPermission(Permissions.RolesManage)]
    [EndpointSummary("Create a role")]
    [ProducesResponseType<RoleDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create(CreateRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await createRole.HandleAsync(
            new CreateRoleCommand(
                request.Name, request.Description, User.GetUserId(), User.GetRoles(), this.GetUserAgent(),
                this.GetIpAddress(),
                request.IsRequestable, request.MaxGrantHours),
            cancellationToken);

        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result);
    }

    [HttpPut("{id}")]
    [HasPermission(Permissions.RolesManage)]
    [EndpointSummary("Update a role")]
    [ProducesResponseType<RoleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Update(string id, UpdateRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await updateRole.HandleAsync(
            new UpdateRoleCommand(
                id, request.Name, request.Description, User.GetUserId(), User.GetRoles(), this.GetUserAgent(),
                this.GetIpAddress(),
                request.IsRequestable, request.MaxGrantHours),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPut("{id}/permissions")]
    [HasPermission(Permissions.RolesManage)]
    [EndpointSummary("Replace the permissions of a role")]
    [ProducesResponseType<RoleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SetPermissions(
        string id, SetRolePermissionsRequest request, CancellationToken cancellationToken)
    {
        var result = await setRolePermissions.HandleAsync(
            new SetRolePermissionsCommand(
                id, request.Permissions, User.GetUserId(), User.GetRoles(), this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpDelete("{id}")]
    [HasPermission(Permissions.RolesManage)]
    [EndpointSummary("Delete a role")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        var result = await deleteRole.HandleAsync(
            new DeleteRoleCommand(id, User.GetUserId(), User.GetRoles(), this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
