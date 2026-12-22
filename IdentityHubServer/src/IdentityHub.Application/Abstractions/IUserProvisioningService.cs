using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IUserProvisioningService
{
    Task<Result<UserListItemDto>> CreateWithPendingPasswordAsync(
        string fullName, string email, string? phoneNumber, string password, IReadOnlyList<string> roles);

    Task<Result> ResetTwoFactorAsync(string userId);
}
