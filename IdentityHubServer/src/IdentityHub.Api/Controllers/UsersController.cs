using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController(
    IQueryHandler<GetCurrentUserQuery, UserDto> getCurrentUser,
    ICommandHandler<UpdateProfileCommand, UserDto> updateProfile,
    ICommandHandler<AssignRoleCommand, Unit> assignRole,
    ICommandHandler<RemoveRoleCommand, Unit> removeRole) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await getCurrentUser.HandleAsync(new GetCurrentUserQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateProfileCommand(
            User.GetUserId(), request.FullName, request.PhoneNumber, request.CurrentPassword, request.NewPassword);

        var result = await updateProfile.HandleAsync(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id}/roles")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AssignRole(string id, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await assignRole.HandleAsync(new AssignRoleCommand(id, request.Role), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpDelete("{id}/roles/{role}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoveRole(string id, string role, CancellationToken cancellationToken)
    {
        var result = await removeRole.HandleAsync(new RemoveRoleCommand(id, role), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
