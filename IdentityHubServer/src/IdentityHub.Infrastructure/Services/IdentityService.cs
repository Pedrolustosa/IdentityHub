using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService(
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    AppDbContext context,
    IAuditService audit,
    IOptions<TwoFactorSettings> twoFactorOptions,
    IOptions<AccessRequestSettings> accessRequestOptions,
    PasswordDecoy decoy,
    ILoginThrottle throttle,
    TotpKeyCipher totpKeys,
    IAuthMetrics metrics,
    TimeProvider timeProvider)
    : IAccountService, IRoleService, IProfileService, ICredentialService, ITwoFactorService, IUserProvisioningService
{
    internal static readonly DateTimeOffset DeactivatedUntil = DateTimeOffset.MaxValue;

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
        var subject = LoginThrottleSubject.ForUser(userId);

        if (await throttle.GetBlockAsync(subject, cancellationToken) is { } remaining)
        {
            return Result.Throttled(
                remaining, "Too many failed attempts. Try again later.", ErrorCodes.LoginTemporarilyBlocked);
        }

        if (!await verify())
        {
            if (failureAction == AuditAction.TwoFactorVerificationFailed)
            {
                metrics.TwoFactorFailed();
            }

            await audit.TryRecordAsync(
                new AuditEntry(failureAction, userId, null, null, null, ipAddress, userAgent, route, false),
                cancellationToken);

            if ((await throttle.RecordFailureAsync(subject, cancellationToken)).BlockedNow)
            {
                await audit.TryRecordAsync(
                    new AuditEntry(
                        AuditAction.LoginBlocked, userId, null, null, null, ipAddress, userAgent, route, false),
                    cancellationToken);
            }

            return Result.Failure(ErrorKind.Validation, failureMessage, failureCode);
        }

        await throttle.RecordSuccessAsync(subject, cancellationToken);

        return Result.Success();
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

    private static string CodeOf(IdentityResult result, string fallback)
    {
        return result.Errors.Select(error => error.Code).FirstOrDefault() switch
        {
            nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)
                => ErrorCodes.RegistrationConflict,
            nameof(IdentityErrorDescriber.DuplicateRoleName) => ErrorCodes.RoleNameInUse,
            nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName)
                => ErrorCodes.InvalidEmail,
            nameof(IdentityErrorDescriber.InvalidRoleName) => ErrorCodes.InvalidRoleName,
            { } code when code.StartsWith("Password", StringComparison.Ordinal) => ErrorCodes.PasswordPolicy,
            _ => fallback,
        };
    }

    private static string JoinErrors(IdentityResult result)
    {
        return string.Join(" ", result.Errors.Select(error => error.Description));
    }
}
