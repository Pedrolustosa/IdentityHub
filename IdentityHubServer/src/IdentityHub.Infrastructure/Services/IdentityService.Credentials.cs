using IdentityHub.Application.Common;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
    private static readonly ApplicationUser DecoyUser = new();

    public async Task<bool> CheckPasswordAsync(string userId, string password)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is not null && await userManager.CheckPasswordAsync(user, password);
    }

    public void VerifyDecoyPassword(string password) =>
        _ = userManager.PasswordHasher.VerifyHashedPassword(DecoyUser, decoy.Hash, password);

    public void HashDecoyPassword(string password) => _ = userManager.PasswordHasher.HashPassword(DecoyUser, password);

    public async Task<Result> ValidatePasswordAsync(string password)
    {
        var errors = new List<IdentityError>();

        foreach (var validator in userManager.PasswordValidators)
        {
            var validated = await validator.ValidateAsync(userManager, DecoyUser, password);
            errors.AddRange(validated.Errors);
        }

        return errors.Count == 0
            ? Result.Success()
            : Result.Failure(ErrorKind.Validation, JoinErrors(IdentityResult.Failed([.. errors])), ErrorCodes.PasswordPolicy);
    }

    public Task<Result> VerifyCurrentPasswordAsync(
        string userId, string password, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default) =>
        VerifySecretAsync(
            userId,
            route,
            ipAddress,
            userAgent,
            AuditAction.PasswordVerificationFailed,
            ErrorCodes.InvalidPassword,
            "Invalid password.",
            async () => await CheckPasswordAsync(userId, password),
            cancellationToken);

    public async Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        var mustChangePassword = user.MustChangePassword;
        user.MustChangePassword = false;

        var changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);

        if (changed.Succeeded)
        {
            return Result.Success();
        }

        user.MustChangePassword = mustChangePassword;

        var concurrency = userManager.ErrorDescriber.ConcurrencyFailure().Code;

        if (changed.Errors.Any(error => error.Code == concurrency))
        {
            return Result.Failure(
                ErrorKind.Conflict, "The account was changed by another operation. Try again.", ErrorCodes.ConcurrentUpdate);
        }

        var mismatch = userManager.ErrorDescriber.PasswordMismatch().Code;

        return Result.Failure(
            ErrorKind.Validation,
            JoinErrors(changed),
            changed.Errors.Any(error => error.Code == mismatch) ? ErrorCodes.InvalidPassword : ErrorCodes.PasswordPolicy);
    }

    public async Task<string?> GeneratePasswordResetTokenAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : await userManager.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<Result> ResetPasswordAsync(string userId, string token, string newPassword)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken);
        }

        var mustChangePassword = user.MustChangePassword;
        var emailConfirmed = user.EmailConfirmed;
        user.MustChangePassword = false;
        user.EmailConfirmed = true;

        var reset = await userManager.ResetPasswordAsync(user, token, newPassword);

        if (reset.Succeeded)
        {
            return Result.Success();
        }

        user.MustChangePassword = mustChangePassword;
        user.EmailConfirmed = emailConfirmed;

        var invalidToken = userManager.ErrorDescriber.InvalidToken().Code;

        return reset.Errors.Any(error => error.Code == invalidToken)
            ? Result.Failure(ErrorKind.Validation, "Invalid or expired token.", ErrorCodes.InvalidResetToken)
            : Result.Failure(ErrorKind.Validation, JoinErrors(reset), ErrorCodes.PasswordPolicy);
    }

    public async Task<bool> IsLockedOutAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is not null && user.LockoutEnd != DeactivatedUntil && await userManager.IsLockedOutAsync(user);
    }
}
