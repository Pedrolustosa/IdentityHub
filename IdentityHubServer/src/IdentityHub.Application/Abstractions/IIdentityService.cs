using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IIdentityService
{
    Task<Result<UserDto>> CreateUserAsync(string fullName, string email, string? phoneNumber, string password, string role);
    Task<UserDto?> FindByEmailAsync(string email);
    Task<UserDto?> FindByIdAsync(string userId);
    Task<bool> CheckPasswordAsync(string userId, string password);
    void VerifyDecoyPassword(string password);
    void HashDecoyPassword(string password);
    Task<Result> ValidatePasswordAsync(string password);
    Task<string?> GenerateEmailConfirmationTokenAsync(string userId);
    Task<Result<UserDto>> ConfirmEmailAsync(string userId, string token);
    Task<Result> VerifyCurrentPasswordAsync(
        string userId, string password, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<Result> VerifyTwoFactorCodeAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<Result> VerifyAuthenticatorOrRecoveryAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<bool> IsActiveAsync(string userId);
    Task<(string FileName, DateTime UpdatedAt)?> GetAvatarAsync(string userId);
    Task<Result<UserDto>> SetAvatarAsync(string userId, string? fileName, DateTime? updatedAt);
    Task<Result<UserDto>> UpdateProfileAsync(string userId, string fullName, string? phoneNumber);
    Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword);
    Task<string?> GeneratePasswordResetTokenAsync(string userId);
    Task<Result> ResetPasswordAsync(string userId, string token, string newPassword);
    Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken);
    Task<RoleDto?> FindRoleByIdAsync(string roleId, CancellationToken cancellationToken);
    Task<bool> RoleNameExistsAsync(string name, string? exceptRoleId, CancellationToken cancellationToken);
    Task<Result<RoleDto>> CreateRoleAsync(
        string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken);
    Task<Result<RoleDto>> UpdateRoleAsync(
        string roleId, string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken);
    Task SetRolePermissionsAsync(string roleId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken);
    Task<Result> DeleteRoleAsync(string roleId, CancellationToken cancellationToken);
    Task<Result> AddToRoleAsync(string userId, string role);
    Task<Result> RemoveFromRoleAsync(string userId, string role);
    Task<PagedResponse<UserListItemDto>> ListUsersAsync(
        string? search, string? role, bool? isActive, int page, int pageSize, CancellationToken cancellationToken);
    Task<Result<UserListItemDto>> SetActiveAsync(string userId, bool isActive);
    Task<int> CountActiveAdminsAsync(string? exceptUserId = null);
    Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(string userId);
    Task<AuthenticatorSetupDto?> ResetAuthenticatorAsync(string userId);
    Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code);
    Task<IReadOnlyList<string>?> EnableTwoFactorAsync(string userId);
    Task<bool> DisableTwoFactorAsync(string userId);
    Task<IReadOnlyList<string>?> GenerateRecoveryCodesAsync(string userId);
    Task<bool> RedeemRecoveryCodeAsync(string userId, string code);
    Task<bool> IsLockedOutAsync(string userId);
    Task RecordAccessFailedAsync(string userId);
    Task ResetAccessFailedCountAsync(string userId);
}
