using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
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
            var email = search.Trim().ToLower();
            var name = SearchText.Normalize(search.Trim());
            query = query.Where(user => user.SearchName.Contains(name) || user.Email!.ToLower().Contains(email));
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
            .OrderBy(user => user.SearchName)
            .ThenBy(user => user.Id)
            .Skip(Paging.Offset(page, pageSize))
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
            return Result<UserListItemDto>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        if (!isActive)
        {
            var enabled = await userManager.SetLockoutEnabledAsync(user, true);

            if (!enabled.Succeeded)
            {
                return Result<UserListItemDto>.Failure(ErrorKind.Validation, JoinErrors(enabled), ErrorCodes.AccountUpdateRejected);
            }
        }

        var updated = await userManager.SetLockoutEndDateAsync(user, isActive ? null : DeactivatedUntil);

        if (!updated.Succeeded)
        {
            return Result<UserListItemDto>.Failure(ErrorKind.Validation, JoinErrors(updated), ErrorCodes.AccountUpdateRejected);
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
            user.AvatarUpdatedAt?.Ticks,
            user.TwoFactorEnabled);
    }

    public async Task<Result<UserDto>> CreateUserAsync(
        string fullName, string email, string? phoneNumber, string password, string role)
    {
        var created = await CreateAccountAsync(
            new NewAccount(fullName, email, phoneNumber, false, ErrorCodes.RegistrationConflict), password, [role]);

        return created.IsSuccess
            ? Result<UserDto>.Success(await ToDtoAsync(created.Value!))
            : Result<UserDto>.Failure(created.Kind!.Value, created.Error!, created.Code!);
    }

    private static Result<ApplicationUser> AlreadyRegistered(NewAccount account) =>
        Result<ApplicationUser>.Failure(ErrorKind.Conflict, "Email already registered.", account.ConflictCode);

    private async Task<Result<ApplicationUser>> CreateAccountAsync(
        NewAccount account, string password, IReadOnlyList<string> roles)
    {
        if (await userManager.FindByEmailAsync(account.Email) is not null)
        {
            return AlreadyRegistered(account);
        }

        var roleIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in roles)
        {
            if (await roleManager.FindByNameAsync(name) is not { } role)
            {
                return Result<ApplicationUser>.Failure(ErrorKind.Validation, "Role not found.", ErrorCodes.RoleNotFound);
            }

            roleIds.Add(role.Id);
        }

        var user = new ApplicationUser
        {
            UserName = account.Email,
            Email = account.Email,
            FullName = account.FullName,
            PhoneNumber = account.PhoneNumber,
            MustChangePassword = account.MustChangePassword
        };

        var userRoles = roleIds
            .Select(roleId => new IdentityUserRole<string> { UserId = user.Id, RoleId = roleId })
            .ToList();
        context.UserRoles.AddRange(userRoles);

        IdentityResult created;

        try
        {
            created = await userManager.CreateAsync(user, password);
        }
        catch (DbUpdateException exception) when (UniqueViolation.Matches(exception))
        {
            context.Entry(user).State = EntityState.Detached;
            DetachAll(userRoles);

            return AlreadyRegistered(account);
        }

        if (!created.Succeeded)
        {
            DetachAll(userRoles);
            var code = CodeOf(created, ErrorCodes.AccountUpdateRejected);

            return code == ErrorCodes.RegistrationConflict
                ? AlreadyRegistered(account)
                : Result<ApplicationUser>.Failure(ErrorKind.Validation, JoinErrors(created), code);
        }

        return Result<ApplicationUser>.Success(user);
    }

    private void DetachAll(IReadOnlyList<IdentityUserRole<string>> userRoles)
    {
        foreach (var userRole in userRoles)
        {
            context.Entry(userRole).State = EntityState.Detached;
        }
    }

    private sealed record NewAccount(
        string FullName, string Email, string? PhoneNumber, bool MustChangePassword, string ConflictCode);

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

    public async Task<Result> AddToRoleAsync(string userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        if (await userManager.IsInRoleAsync(user, role))
        {
            return Result.Success();
        }

        var added = await userManager.AddToRoleAsync(user, role);

        return added.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(added), ErrorCodes.RoleAssignmentRejected);
    }

    public async Task<Result> RemoveFromRoleAsync(string userId, string role)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return Result.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        if (!await roleManager.RoleExistsAsync(role))
        {
            return Result.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            return Result.Success();
        }

        var removed = await userManager.RemoveFromRoleAsync(user, role);

        return removed.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(removed), ErrorCodes.RoleAssignmentRejected);
    }
}
