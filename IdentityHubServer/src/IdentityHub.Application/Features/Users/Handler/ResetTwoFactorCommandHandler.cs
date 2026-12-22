using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class ResetTwoFactorCommandHandler(
    IAccountService accountService,
    ICredentialService credentialService,
    ITwoFactorService twoFactorService,
    IUserProvisioningService provisioning,
    IPrivilegePolicy privilege,
    UserAccessRevoker revoker,
    IEmailDispatcher emails,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<ResetTwoFactorCommand, Unit>
{
    private const string Route = "DELETE /api/users/{id}/two-factor";

    public async Task<Result<Unit>> HandleAsync(ResetTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.UserTwoFactorReset, command.CurrentUserId, null, command.UserId, null,
            command.IpAddress, command.UserAgent, null, true);

        if (command.UserId == command.CurrentUserId)
        {
            var own = Result<Unit>.Failure(
                ErrorKind.Conflict,
                "Use your own two-factor settings to change your authenticator.",
                ErrorCodes.CannotResetOwnTwoFactor);
            await failures.RecordAsync(own, entry, cancellationToken);
            return own;
        }

        var password = await credentialService.VerifyCurrentPasswordAsync(
            command.CurrentUserId, command.Password, Route, command.IpAddress, command.UserAgent, cancellationToken);

        if (!password.IsSuccess)
        {
            var failed = Result<Unit>.FailureFrom(password);
            await failures.RecordAsync(failed, entry, cancellationToken);
            return failed;
        }

        var target = await accountService.FindByIdAsync(command.UserId);

        if (target is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        entry = entry with { TargetEmail = EmailMask.Mask(target.Email) };

        var allowed = await privilege.EnsureCanModifyUserAsync(
            command.CurrentUserId,
            command.ActorRoles,
            command.UserId,
            command.IpAddress,
            command.UserAgent,
            "reset_two_factor",
            cancellationToken);

        if (allowed.IsSuccess)
        {
            allowed = await privilege.EnsureCanManageUserAsync(
                new PrivilegeActor(command.CurrentUserId, command.ActorRoles, command.IpAddress, command.UserAgent),
                command.UserId,
                PrivilegeOperation.ResetTwoFactor,
                cancellationToken);
        }

        if (!allowed.IsSuccess)
        {
            return Result<Unit>.Failure(allowed.Kind!.Value, allowed.Error!, allowed.Code!);
        }

        var status = await twoFactorService.GetTwoFactorStatusAsync(command.UserId);

        if (!status.Enabled)
        {
            var disabled = Result<Unit>.Failure(
                ErrorKind.Conflict, "Two-factor authentication is not enabled.", ErrorCodes.TwoFactorNotEnabled);
            await failures.RecordAsync(disabled, entry, cancellationToken);
            return disabled;
        }

        var changed = await transaction.ExecuteWithEntriesAsync(
            token => ExecuteAsync(command.UserId, token),
            reset =>
            [
                entry with
                {
                    Details = $"recovery_codes {status.RecoveryCodesLeft}; sessions {reset.Sessions}; api_keys {reset.ApiKeys.Count}"
                },
                .. reset.ApiKeys.ToAuditEntries(command.CurrentUserId, command.IpAddress, command.UserAgent)
            ],
            cancellationToken);
        var result = changed.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(changed.Kind!.Value, changed.Error!, changed.Code!);

        if (result.IsSuccess)
        {
            await revoker.CompleteAsync(command.UserId, changed.Value!, cancellationToken);
            emails.Enqueue(EmailMessage.TwoFactorReset(target.Email, command.Language));
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<UserAccessRevocation>> ExecuteAsync(string userId, CancellationToken cancellationToken)
    {
        var reset = await provisioning.ResetTwoFactorAsync(userId);

        if (!reset.IsSuccess)
        {
            return Result<UserAccessRevocation>.FailureFrom(reset);
        }

        var revocation = await revoker.RevokeAsync(userId, ApiKeyRevocationReason.TwoFactorReset, cancellationToken);

        return Result<UserAccessRevocation>.Success(revocation);
    }
}
