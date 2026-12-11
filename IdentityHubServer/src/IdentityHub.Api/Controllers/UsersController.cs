using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Application.Features.Role.Query;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController(
    IQueryHandler<GetCurrentUserQuery, UserDto> getCurrentUser,
    IQueryHandler<ListUsersQuery, PagedResponse<UserListItemDto>> listUsers,
    ICommandHandler<UpdateProfileCommand, UserDto> updateProfile,
    ICommandHandler<SetUserStatusCommand, UserListItemDto> setUserStatus,
    ICommandHandler<AssignRoleCommand, Unit> assignRole,
    ICommandHandler<RemoveRoleCommand, Unit> removeRole,
    IQueryHandler<GetMyPermissionsQuery, PermissionsResponse> getMyPermissions) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.UsersRead, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> List([FromQuery] ListUsersRequest request, CancellationToken cancellationToken)
    {
        var query = new ListUsersQuery(request.Search, request.Role, request.IsActive, request.Page, request.PageSize);

        var result = await listUsers.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await getCurrentUser.HandleAsync(new GetCurrentUserQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("me/permissions")]
    public async Task<IActionResult> GetMyPermissions(CancellationToken cancellationToken)
    {
        var result = await getMyPermissions.HandleAsync(new GetMyPermissionsQuery(User.GetRoles()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPut("me")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> UpdateMe(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateProfileCommand(
            User.GetUserId(),
            request.FullName,
            request.PhoneNumber,
            request.CurrentPassword,
            request.NewPassword,
            this.GetUserAgent(),
            this.GetIpAddress());

        var result = await updateProfile.HandleAsync(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPatch("{id}/status")]
    [HasPermission(Permissions.UsersManage, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> UpdateStatus(
        string id, UpdateUserStatusRequest request, CancellationToken cancellationToken)
    {
        var result = await setUserStatus.HandleAsync(
            new SetUserStatusCommand(id, request.IsActive, User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id}/roles")]
    [HasPermission(Permissions.UsersManage, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> AssignRole(string id, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await assignRole.HandleAsync(new AssignRoleCommand(
                id, request.Role, User.GetUserId(), User.IsAdmin(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpDelete("{id}/roles/{role}")]
    [HasPermission(Permissions.UsersManage, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> RemoveRole(string id, string role, CancellationToken cancellationToken)
    {
        var result = await removeRole.HandleAsync(
            new RemoveRoleCommand(id, role, User.GetUserId(), User.IsAdmin(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
