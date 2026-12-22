using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IAccountService
{
    Task<Result<UserDto>> CreateUserAsync(string fullName, string email, string? phoneNumber, string password, string role);
    Task<UserDto?> FindByEmailAsync(string email);
    Task<UserDto?> FindByIdAsync(string userId);
    Task<string?> GenerateEmailConfirmationTokenAsync(string userId);
    Task<Result<UserDto>> ConfirmEmailAsync(string userId, string token);
    Task<bool> IsActiveAsync(string userId);
    Task<Result> AddToRoleAsync(string userId, string role);
    Task<Result> RemoveFromRoleAsync(string userId, string role);
    Task<PagedResponse<UserListItemDto>> ListUsersAsync(
        string? search, string? role, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
    Task<Result<UserListItemDto>> SetActiveAsync(string userId, bool isActive);
    Task<int> CountActiveAdminsAsync(string? exceptUserId = null);
}
