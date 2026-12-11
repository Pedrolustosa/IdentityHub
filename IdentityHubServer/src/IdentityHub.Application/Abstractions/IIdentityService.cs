using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IIdentityService
{
    Task<Result<UserDto>> CreateUserAsync(string fullName, string email, string? phoneNumber, string password, string role);
    Task<UserDto?> FindByEmailAsync(string email);
    Task<UserDto?> FindByIdAsync(string userId);
    Task<bool> CheckPasswordAsync(string userId, string password);
    Task<Result<UserDto>> UpdateProfileAsync(string userId, string fullName, string? phoneNumber);
    Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword);
    Task<IReadOnlyList<string>> GetRolesAsync();
    Task<Result> AddToRoleAsync(string userId, string role);
    Task<Result> RemoveFromRoleAsync(string userId, string role);
}
