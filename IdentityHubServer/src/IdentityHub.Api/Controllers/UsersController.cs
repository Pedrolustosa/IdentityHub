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
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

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
    IQueryHandler<GetMyPermissionsQuery, PermissionsResponse> getMyPermissions,
    ICommandHandler<UploadAvatarCommand, UserDto> uploadAvatar,
    ICommandHandler<RemoveAvatarCommand, Unit> removeAvatar,
    IQueryHandler<GetAvatarQuery, AvatarFileDto> getAvatar,
    IOptions<StorageSettings> storageSettings) : ControllerBase
{
    private const long AvatarRequestLimit = 2 * 1024 * 1024 + 64 * 1024;

    [HttpGet]
    [HasPermission(Permissions.UsersRead, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> List([FromQuery] ListUsersRequest request, CancellationToken cancellationToken)
    {
        var query = new ListUsersQuery(request.Search, request.Role, request.IsActive, request.Page, request.PageSize);

        var result = await listUsers.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("me")]
    [AllowPasswordChangePending]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await getCurrentUser.HandleAsync(new GetCurrentUserQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("me/permissions")]
    public async Task<IActionResult> GetMyPermissions(CancellationToken cancellationToken)
    {
        var result = await getMyPermissions.HandleAsync(new GetMyPermissionsQuery(User.GetUserId(), User.GetRoles()), cancellationToken);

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
            new SetUserStatusCommand(
                id,
                request.IsActive,
                User.GetUserId(),
                User.GetRoles(),
                User.IsAdmin(),
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id}/roles")]
    [HasPermission(Permissions.UsersManage, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> AssignRole(string id, AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var result = await assignRole.HandleAsync(new AssignRoleCommand(
                id,
                request.Role,
                User.GetUserId(),
                User.GetRoles(),
                User.IsAdmin(),
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpDelete("{id}/roles/{role}")]
    [HasPermission(Permissions.UsersManage, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    public async Task<IActionResult> RemoveRole(string id, string role, CancellationToken cancellationToken)
    {
        var result = await removeRole.HandleAsync(
            new RemoveRoleCommand(
                id,
                role,
                User.GetUserId(),
                User.GetRoles(),
                User.IsAdmin(),
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPut("me/avatar")]
    [EnableRateLimiting(ServiceCollectionExtensions.AvatarPolicy)]
    [RequestSizeLimit(AvatarRequestLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = AvatarRequestLimit)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadAvatar(IFormFile? file, CancellationToken cancellationToken)
    {
        var maxBytes = storageSettings.Value.MaxAvatarBytes;

        if (file is null || file.Length == 0)
        {
            return this.ToProblem(Result.Failure(ErrorKind.Validation, "No image was sent.", ErrorCodes.AvatarEmpty));
        }

        if (file.Length > maxBytes)
        {
            return this.ToProblem(Result.Failure(ErrorKind.Validation, "The image is too large.", ErrorCodes.AvatarTooLarge));
        }

        await using var content = file.OpenReadStream();

        var result = await uploadAvatar.HandleAsync(
            new UploadAvatarCommand(User.GetUserId(), content, file.Length, maxBytes, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpDelete("me/avatar")]
    [EnableRateLimiting(ServiceCollectionExtensions.AvatarPolicy)]
    public async Task<IActionResult> RemoveAvatar(CancellationToken cancellationToken)
    {
        var result = await removeAvatar.HandleAsync(
            new RemoveAvatarCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpGet("{id}/avatar")]
    public async Task<IActionResult> GetAvatar(string id, CancellationToken cancellationToken)
    {
        var result = await getAvatar.HandleAsync(new GetAvatarQuery(id), cancellationToken);

        if (!result.IsSuccess)
        {
            return this.ToProblem(result);
        }

        var avatar = result.Value!;

        Response.Headers.CacheControl = "private, max-age=86400";
        Response.Headers.XContentTypeOptions = "nosniff";

        return File(avatar.Content, avatar.ContentType, null, new EntityTagHeaderValue($"\"{avatar.Version}\""));
    }
}
