using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Services;

public class IdentityService(
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    AppDbContext context,
    IAuditService audit,
    IOptions<TwoFactorSettings> twoFactorOptions,
    IOptions<AccessRequestSettings> accessRequestOptions,
    PasswordDecoy decoy,
    IAuthMetrics metrics) : IIdentityService
{
    private const int RecoveryCodeCount = 8;

    private static readonly ApplicationUser DecoyUser = new();

    internal static readonly DateTimeOffset DeactivatedUntil = DateTimeOffset.MaxValue;

    public async Task<bool> IsActiveAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is not null && IsActive(user);
    }

    public async Task<PagedResponse<UserListItemDto>> ListUsersAsync(
        string? search, string? role, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = userManager.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(user =>
                user.FullName.ToLower().Contains(term) || user.Email!.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalized = roleManager.NormalizeKey(role.Trim());
            query = query.Where(user => context.UserRoles.Any(userRole =>
                userRole.UserId == user.Id
                && context.Roles.Any(item => item.Id == userRole.RoleId && item.NormalizedName == normalized)));
        }

        if (isActive is not null)
        {
            query = isActive.Value
                ? query.Where(user => user.LockoutEnd == null || user.LockoutEnd != DeactivatedUntil)
                : query.Where(user => user.LockoutEnd == DeactivatedUntil);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var users = await query
            .OrderBy(user => user.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var userIds = users.Select(user => user.Id).ToList();

        var roles = await context.UserRoles
            .Where(userRole => userIds.Contains(userRole.UserId))
            .Join(context.Roles, userRole => userRole.RoleId, item => item.Id,
                (userRole, item) => new { userRole.UserId, item.Name })
            .ToListAsync(cancellationToken);

        var items = users
            .Select(user => ToListItem(
                user,
                roles.Where(item => item.UserId == user.Id).Select(item => item.Name!).OrderBy(name => name).ToList()))
            .ToList();

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResponse<UserListItemDto>(items, page, pageSize, totalCount, totalPages);
    }

    public async Task<Result<UserListItemDto>> SetActiveAsync(string userId, bool isActive)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result<UserListItemDto>.Failure(ErrorKind.NotFound, "User not found.");
        }

        if (!isActive)
        {
            var enabled = await userManager.SetLockoutEnabledAsync(user, true);

            if (!enabled.Succeeded)
            {
                return Result<UserListItemDto>.Failure(ErrorKind.Validation, JoinErrors(enabled));
            }
        }

        var updated = await userManager.SetLockoutEndDateAsync(user, isActive ? null : DeactivatedUntil);

        if (!updated.Succeeded)
        {
            return Result<UserListItemDto>.Failure(ErrorKind.Validation, JoinErrors(updated));
        }

        var roles = await userManager.GetRolesAsync(user);

        return Result<UserListItemDto>.Success(ToListItem(user, roles.OrderBy(name => name).ToList()));
    }

    public Task<int> CountActiveAdminsAsync(string? exceptUserId = null)
    {
        return userManager.Users
            .Where(user => (user.LockoutEnd == null || user.LockoutEnd != DeactivatedUntil)
                && (exceptUserId == null || user.Id != exceptUserId))
            .Where(user => context.UserRoles.Any(userRole =>
                userRole.UserId == user.Id
                && context.Roles.Any(item => item.Id == userRole.RoleId && item.Name == Roles.Admin)))
            .CountAsync();
    }

    private static bool IsActive(ApplicationUser user)
    {
        return user.LockoutEnd != DeactivatedUntil;
    }

    private static UserListItemDto ToListItem(ApplicationUser user, IReadOnlyList<string> roles)
    {
        return new UserListItemDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            roles,
            IsActive(user),
            user.AvatarFileName is not null,
            user.AvatarUpdatedAt?.Ticks);
    }

    public async Task<Result<UserDto>> CreateUserAsync(
        string fullName, string email, string? phoneNumber, string password, string role)
    {
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return Result<UserDto>.Failure(ErrorKind.Conflict, "Email already registered.");
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            return Result<UserDto>.Failure(ErrorKind.Validation, "Role not found.", ErrorCodes.RoleNotFound);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = phoneNumber
        };

        var created = await userManager.CreateAsync(user, password);

        if (!created.Succeeded)
        {
            return Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(created));
        }

        var added = await userManager.AddToRoleAsync(user, role);

        if (!added.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(added));
        }

        return Result<UserDto>.Success(await ToDtoAsync(user));
    }

    public async Task<UserDto?> FindByEmailAsync(string email)
    {
        var user = await userManager.FindByEmailAsync(email);
        return user is null ? null : await ToDtoAsync(user);
    }

    public async Task<UserDto?> FindByIdAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : await ToDtoAsync(user);
    }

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
            : Result.Failure(ErrorKind.Validation, JoinErrors(IdentityResult.Failed([.. errors])));
    }

    public async Task<string?> GenerateEmailConfirmationTokenAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : await userManager.GenerateEmailConfirmationTokenAsync(user);
    }

    public async Task<Result<UserDto>> ConfirmEmailAsync(string userId, string token)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null || user.EmailConfirmed || string.IsNullOrWhiteSpace(token))
        {
            return Result<UserDto>.Failure(
                ErrorKind.Validation, "Invalid or expired confirmation link.", ErrorCodes.InvalidConfirmationToken);
        }

        var confirmed = await userManager.ConfirmEmailAsync(user, token);

        return confirmed.Succeeded
            ? Result<UserDto>.Success(await ToDtoAsync(user))
            : Result<UserDto>.Failure(
                ErrorKind.Validation, "Invalid or expired confirmation link.", ErrorCodes.InvalidConfirmationToken);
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

    public Task<Result> VerifyTwoFactorCodeAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default) =>
        VerifySecretAsync(
            userId,
            route,
            ipAddress,
            userAgent,
            AuditAction.TwoFactorVerificationFailed,
            ErrorCodes.InvalidTwoFactorCode,
            "Invalid verification code.",
            async () => await VerifyAuthenticatorCodeAsync(userId, code),
            cancellationToken);

    public Task<Result> VerifyAuthenticatorOrRecoveryAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        var trimmed = code.Trim();
        var isTotp = trimmed.Length == 6 && trimmed.All(char.IsAsciiDigit);

        return VerifySecretAsync(
            userId,
            route,
            ipAddress,
            userAgent,
            AuditAction.TwoFactorVerificationFailed,
            ErrorCodes.InvalidTwoFactorCode,
            "Invalid verification code.",
            async () => isTotp
                ? await VerifyAuthenticatorCodeAsync(userId, trimmed)
                : await RedeemRecoveryCodeAsync(userId, trimmed),
            cancellationToken);
    }

    private async Task<Result> VerifySecretAsync(
        string userId,
        string route,
        string? ipAddress,
        string? userAgent,
        AuditAction failureAction,
        string failureCode,
        string failureMessage,
        Func<Task<bool>> verify,
        CancellationToken cancellationToken)
    {
        if (await IsLockedOutAsync(userId))
        {
            return Result.Failure(ErrorKind.Unauthorized, "Invalid email or password.", ErrorCodes.LockedOut);
        }

        if (!await verify())
        {
            await RecordAccessFailedAsync(userId);

            if (failureAction == AuditAction.TwoFactorVerificationFailed)
            {
                metrics.TwoFactorFailed();
            }

            await audit.TryRecordAsync(
                new AuditEntry(failureAction, userId, null, null, null, ipAddress, userAgent, route, false),
                cancellationToken);

            if (await IsLockedOutAsync(userId))
            {
                await audit.TryRecordAsync(
                    new AuditEntry(
                        AuditAction.AccountLocked, userId, null, null, null, ipAddress, userAgent, route, false),
                    cancellationToken);
            }

            return Result.Failure(ErrorKind.Validation, failureMessage, failureCode);
        }

        await ResetAccessFailedCountAsync(userId);

        return Result.Success();
    }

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
            return Result<UserDto>.Failure(ErrorKind.NotFound, "User not found.");
        }

        user.AvatarFileName = fileName;
        user.AvatarUpdatedAt = updatedAt;

        var updated = await userManager.UpdateAsync(user);

        return updated.Succeeded
            ? Result<UserDto>.Success(await ToDtoAsync(user))
            : Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(updated));
    }

    public async Task<Result<UserDto>> UpdateProfileAsync(string userId, string fullName, string? phoneNumber)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result<UserDto>.Failure(ErrorKind.NotFound, "User not found.");
        }

        user.FullName = fullName;
        user.PhoneNumber = phoneNumber;

        var updated = await userManager.UpdateAsync(user);

        return updated.Succeeded
            ? Result<UserDto>.Success(await ToDtoAsync(user))
            : Result<UserDto>.Failure(ErrorKind.Validation, JoinErrors(updated));
    }

    public async Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.");
        }

        var mustChangePassword = user.MustChangePassword;
        user.MustChangePassword = false;

        var changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);

        if (changed.Succeeded)
        {
            return Result.Success();
        }

        user.MustChangePassword = mustChangePassword;

        var mismatch = userManager.ErrorDescriber.PasswordMismatch().Code;

        return Result.Failure(
            ErrorKind.Validation,
            JoinErrors(changed),
            changed.Errors.Any(error => error.Code == mismatch) ? ErrorCodes.InvalidPassword : null);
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
            : Result.Failure(ErrorKind.Validation, JoinErrors(reset));
    }

    public async Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken)
    {
        var roles = await roleManager.Roles.AsNoTracking().OrderBy(role => role.Name).ToListAsync(cancellationToken);

        var userCounts = await context.UserRoles
            .GroupBy(userRole => userRole.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.RoleId, item => item.Count, cancellationToken);

        var permissions = await context.RolePermissions
            .AsNoTracking()
            .Select(item => new { item.RoleId, item.Permission })
            .ToListAsync(cancellationToken);

        return roles
            .Select(role => ToRoleDto(
                role,
                userCounts.GetValueOrDefault(role.Id),
                permissions.Where(item => item.RoleId == role.Id).Select(item => item.Permission)))
            .ToList();
    }

    public async Task<RoleDto?> FindRoleByIdAsync(string roleId, CancellationToken cancellationToken)
    {
        var role = await roleManager.Roles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == roleId, cancellationToken);

        if (role is null)
        {
            return null;
        }

        var userCount = await context.UserRoles.CountAsync(userRole => userRole.RoleId == role.Id, cancellationToken);
        var permissions = await context.RolePermissions
            .Where(item => item.RoleId == role.Id)
            .Select(item => item.Permission)
            .ToListAsync(cancellationToken);

        return ToRoleDto(role, userCount, permissions);
    }

    public Task<bool> RoleNameExistsAsync(string name, string? exceptRoleId, CancellationToken cancellationToken)
    {
        var normalized = roleManager.NormalizeKey(name.Trim());

        return roleManager.Roles.AnyAsync(
            role => role.NormalizedName == normalized && (exceptRoleId == null || role.Id != exceptRoleId),
            cancellationToken);
    }

    public async Task<Result<RoleDto>> CreateRoleAsync(
        string name, string? description, bool isRequestable, int? maxGrantHours, CancellationToken cancellationToken)
    {
        var role = new ApplicationRole(name)
        {
            Description = description,
            IsSystem = false,
            IsRequestable = isRequestable,
            MaxGrantHours = maxGrantHours
        };
        var created = await roleManager.CreateAsync(role);

        return created.Succeeded
            ? Result<RoleDto>.Success(ToRoleDto(role, 0, []))
            : Result<RoleDto>.Failure(ErrorKind.Validation, JoinErrors(created));
    }

    public async Task<Result<RoleDto>> UpdateRoleAsync(
        string roleId, string name, string? description, bool isRequestable, int? maxGrantHours,
        CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(roleId);

        if (role is null)
        {
            return Result<RoleDto>.Failure(ErrorKind.NotFound, "Role not found.");
        }

        role.Name = name;
        role.Description = description;
        role.IsRequestable = isRequestable;
        role.MaxGrantHours = maxGrantHours;

        var updated = await roleManager.UpdateAsync(role);

        if (!updated.Succeeded)
        {
            return Result<RoleDto>.Failure(ErrorKind.Validation, JoinErrors(updated));
        }

        var dto = await FindRoleByIdAsync(role.Id, cancellationToken);

        return Result<RoleDto>.Success(dto!);
    }

    public async Task SetRolePermissionsAsync(
        string roleId, IReadOnlyCollection<string> permissions, CancellationToken cancellationToken)
    {
        var current = await context.RolePermissions.Where(item => item.RoleId == roleId).ToListAsync(cancellationToken);

        context.RolePermissions.RemoveRange(current.Where(item => !permissions.Contains(item.Permission)));
        context.RolePermissions.AddRange(permissions
            .Where(permission => current.All(item => item.Permission != permission))
            .Select(permission => new RolePermission { RoleId = roleId, Permission = permission }));

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> DeleteRoleAsync(string roleId, CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(roleId);

        if (role is null)
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.");
        }

        var deleted = await roleManager.DeleteAsync(role);

        return deleted.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(deleted));
    }

    public async Task<Result> AddToRoleAsync(string userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.");
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.");
        }

        if (await userManager.IsInRoleAsync(user, role))
        {
            return Result.Success();
        }

        var added = await userManager.AddToRoleAsync(user, role);

        return added.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(added));
    }

    public async Task<Result> RemoveFromRoleAsync(string userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.");
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.");
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            return Result.Success();
        }

        var removed = await userManager.RemoveFromRoleAsync(user, role);

        return removed.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(removed));
    }

    private RoleDto ToRoleDto(ApplicationRole role, int userCount, IEnumerable<string> permissions)
    {
        var isAdmin = string.Equals(role.Name, Roles.Admin, StringComparison.OrdinalIgnoreCase);
        var granted = isAdmin ? Permissions.All : Permissions.All.Where(permissions.Contains).ToList();
        var canBeRequestable = isAdmin ? accessRequestOptions.Value.AllowAdminRole : !role.IsSystem;

        return new RoleDto(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystem,
            userCount,
            granted,
            role.IsRequestable,
            role.MaxGrantHours,
            canBeRequestable);
    }

    private async Task<UserDto> ToDtoAsync(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);

        return new UserDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            roles.ToList(),
            user.TwoFactorEnabled,
            user.AvatarFileName is not null,
            user.AvatarUpdatedAt?.Ticks,
            user.MustChangePassword,
            user.TokenVersion,
            user.EmailConfirmed);
    }

    public async Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null || !user.TwoFactorEnabled)
        {
            return new TwoFactorStatusDto(false, 0);
        }

        return new TwoFactorStatusDto(true, await userManager.CountRecoveryCodesAsync(user));
    }

    public async Task<AuthenticatorSetupDto?> ResetAuthenticatorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        await userManager.ResetAuthenticatorKeyAsync(user);
        var key = await userManager.GetAuthenticatorKeyAsync(user);

        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var issuer = Uri.EscapeDataString(twoFactorOptions.Value.Issuer);
        var email = Uri.EscapeDataString(user.Email ?? string.Empty);
        var uri = $"otpauth://totp/{issuer}:{email}?secret={key}&issuer={issuer}&digits=6";

        return new AuthenticatorSetupDto(FormatKey(key), uri);
    }

    public async Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        return user is not null
            && await userManager.VerifyTwoFactorTokenAsync(
                user, userManager.Options.Tokens.AuthenticatorTokenProvider, code.Trim());
    }

    public async Task<IReadOnlyList<string>?> EnableTwoFactorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);

        return enabled.Succeeded ? await GenerateCodesAsync(user) : null;
    }

    public async Task<bool> DisableTwoFactorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return false;
        }

        var disabled = await userManager.SetTwoFactorEnabledAsync(user, false);

        if (!disabled.Succeeded)
        {
            return false;
        }

        await userManager.ResetAuthenticatorKeyAsync(user);
        return true;
    }

    public async Task<IReadOnlyList<string>?> GenerateRecoveryCodesAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : await GenerateCodesAsync(user);
    }

    public async Task<bool> RedeemRecoveryCodeAsync(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var redeemed = await userManager.RedeemTwoFactorRecoveryCodeAsync(user, code.Trim());
        return redeemed.Succeeded;
    }

    public async Task<bool> IsLockedOutAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is not null && user.LockoutEnd != DeactivatedUntil && await userManager.IsLockedOutAsync(user);
    }

    public async Task RecordAccessFailedAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is not null && IsActive(user))
        {
            var wasLockedOut = await userManager.IsLockedOutAsync(user);

            await userManager.AccessFailedAsync(user);

            if (!wasLockedOut && await userManager.IsLockedOutAsync(user))
            {
                metrics.AccountLocked();
            }
        }
    }

    public async Task ResetAccessFailedCountAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return;
        }

        await userManager.ResetAccessFailedCountAsync(user);

        if (user.LockoutEnd is not null && user.LockoutEnd != DeactivatedUntil)
        {
            await userManager.SetLockoutEndDateAsync(user, null);
        }
    }

    private async Task<IReadOnlyList<string>?> GenerateCodesAsync(ApplicationUser user)
    {
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        return codes?.ToList();
    }

    private static string FormatKey(string key)
    {
        var normalized = key.ToUpperInvariant();
        return string.Join(" ", normalized.Chunk(4).Select(chunk => new string(chunk)));
    }

    private static string JoinErrors(IdentityResult result)
    {
        return string.Join(" ", result.Errors.Select(error => error.Description));
    }
}
