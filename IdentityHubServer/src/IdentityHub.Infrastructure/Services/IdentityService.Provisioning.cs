using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Infrastructure.Identity;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
    public async Task<Result<UserListItemDto>> CreateWithPendingPasswordAsync(
        string fullName, string email, string? phoneNumber, string password, IReadOnlyList<string> roles)
    {
        var created = await CreateAccountAsync(
            new NewAccount(fullName, email, phoneNumber, true, ErrorCodes.UserAlreadyExists), password, roles);

        if (!created.IsSuccess)
        {
            return Result<UserListItemDto>.Failure(created.Kind!.Value, created.Error!, created.Code!);
        }

        var user = created.Value!;
        var names = await userManager.GetRolesAsync(user);

        return Result<UserListItemDto>.Success(ToListItem(user, names.OrderBy(name => name).ToList()));
    }

    public async Task<Result> ResetTwoFactorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        var disabled = await userManager.SetTwoFactorEnabledAsync(user, false);

        if (!disabled.Succeeded)
        {
            return Result.Failure(ErrorKind.Validation, JoinErrors(disabled), ErrorCodes.AccountUpdateRejected);
        }

        foreach (var name in new[] { ProtectedUserStore.AuthenticatorKeyName, ProtectedUserStore.RecoveryCodesName })
        {
            var removed = await userManager.RemoveAuthenticationTokenAsync(user, ProtectedUserStore.InternalLoginProvider, name);

            if (!removed.Succeeded)
            {
                return Result.Failure(ErrorKind.Validation, JoinErrors(removed), ErrorCodes.AccountUpdateRejected);
            }
        }

        await ClearTwoFactorLastStepAsync(userId);

        return Result.Success();
    }
}
