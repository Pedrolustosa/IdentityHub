using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IProfileService
{
    Task<(string FileName, DateTime UpdatedAt)?> GetAvatarAsync(string userId);
    Task<Result<UserDto>> SetAvatarAsync(string userId, string? fileName, DateTime? updatedAt);
    Task<Result<UserDto>> UpdateProfileAsync(string userId, string fullName, string? phoneNumber);
}
