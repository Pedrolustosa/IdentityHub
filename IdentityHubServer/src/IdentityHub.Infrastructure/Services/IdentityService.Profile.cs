using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
    public async Task<(string FileName, DateTime UpdatedAt)?> GetAvatarAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        return user is { AvatarFileName: { } fileName, AvatarUpdatedAt: { } updatedAt }
            ? (fileName, updatedAt)
            : null;
    }

    public async Task<Result<UserDto>> SetAvatarAsync(string userId, string? fileName, DateTime? updatedAt)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result<UserDto>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        user.AvatarFileName = fileName;
        user.AvatarUpdatedAt = updatedAt;

        var updated = await userManager.UpdateAsync(user);

        return updated.Succeeded
            ? Result<UserDto>.Success(await ToDtoAsync(user))
            : Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(updated), ErrorCodes.AccountUpdateRejected);
    }

    public async Task<Result<UserDto>> UpdateProfileAsync(string userId, string fullName, string? phoneNumber)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result<UserDto>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        user.FullName = fullName;
        user.PhoneNumber = phoneNumber;

        var updated = await userManager.UpdateAsync(user);

        return updated.Succeeded
            ? Result<UserDto>.Success(await ToDtoAsync(user))
            : Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(updated), ErrorCodes.AccountUpdateRejected);
    }
}
