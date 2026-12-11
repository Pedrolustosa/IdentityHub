using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Services;

public class IdentityService(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager) : IIdentityService
{
    public async Task<Result<UserDto>> CreateUserAsync(
        string fullName, string email, string? phoneNumber, string password, string role)
    {
        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return Result<UserDto>.Failure(ErrorKind.Conflict, "Email already registered.");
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

        var changed = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);

        return changed.Succeeded
            ? Result.Success()
            : Result.Failure(ErrorKind.Validation, JoinErrors(changed));
    }

    public async Task<IReadOnlyList<string>> GetRolesAsync()
    {
        return await roleManager.Roles.Select(role => role.Name!).OrderBy(name => name).ToListAsync();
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

        if (!await userManager.IsInRoleAsync(user, role))
        {
            return Result.Success();
        }

        var removed = await userManager.RemoveFromRoleAsync(user, role);

        return removed.Succeeded ? Result.Success() : Result.Failure(ErrorKind.Validation, JoinErrors(removed));
    }

    private async Task<UserDto> ToDtoAsync(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);

        return new UserDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber,
            roles.ToList());
    }

    private static string JoinErrors(IdentityResult result)
    {
        return string.Join(" ", result.Errors.Select(error => error.Description));
    }
}
