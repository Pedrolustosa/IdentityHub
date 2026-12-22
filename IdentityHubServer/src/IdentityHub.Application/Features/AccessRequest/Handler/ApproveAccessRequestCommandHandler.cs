using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class ApproveAccessRequestCommandHandler(
    IAccessRequestRepository requests,
    IAccountService accountService,
    IRoleService roleService,
    IPermissionService permissions,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<ApproveAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(ApproveAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null)
        {
            return AccessRequestRules.NotFound();
        }

        var entry = AccessRequestRules.ReviewEntry(
            AuditAction.AccessApproved, command.ActorUserId, request, command.Hours, command.IpAddress, command.UserAgent);

        var owns = await EnsureOwnsAsync(command, request, cancellationToken);

        if (!owns.IsSuccess)
        {
            return Result<AccessRequestDto>.Failure(owns.Kind!.Value, owns.Error!, owns.Code!);
        }

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, request, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            permissions.InvalidateUser(request.RequesterId);
            sessions.InvalidateUser(request.RequesterId);
            metrics.AccessRequestChanged(AccessRequestEvent.Approved);
        }
        else if (result.Code == ErrorCodes.PrivilegeEscalation)
        {
            metrics.PrivilegeEscalationBlocked(PrivilegeOperation.ApproveAccessRequest);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result> EnsureOwnsAsync(
        ApproveAccessRequestCommand command, Entity request, CancellationToken cancellationToken)
    {
        if (request.RequesterId == command.ActorUserId)
        {
            return Result.Success();
        }

        var role = await roleService.FindRoleByIdAsync(request.RoleId, cancellationToken);

        if (role is null || !AccessRequestRules.IsRequestable(role))
        {
            return Result.Success();
        }

        return await privilege.EnsureOwnsAsync(
            new PrivilegeActor(command.ActorUserId, command.ActorRoles, command.IpAddress, command.UserAgent),
            role.Permissions,
            PrivilegeOperation.ApproveAccessRequest,
            request.RequesterId,
            cancellationToken);
    }

    private async Task<Result<AccessRequestDto>> ExecuteAsync(
        ApproveAccessRequestCommand command, Entity request, CancellationToken cancellationToken)
    {
        if (request.RequesterId == command.ActorUserId)
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "You cannot review your own request.", ErrorCodes.SelfReview);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (!request.IsOpenPending(now, command.PendingExpirationHours))
        {
            return AccessRequestRules.NotPending();
        }

        if (command.Hours < Entity.MinHours || command.Hours > request.RequestedHours)
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Validation, $"Hours must be between {Entity.MinHours} and {request.RequestedHours}.", ErrorCodes.InvalidGrantHours);
        }

        var role = await roleService.FindRoleByIdAsync(request.RoleId, cancellationToken);

        if (role is null)
        {
            return Result<AccessRequestDto>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        if (!AccessRequestRules.IsRequestable(role))
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "This role cannot be requested temporarily.", ErrorCodes.RoleNotRequestable);
        }

        if (!await privilege.CanGrantAsync(
                command.ActorUserId,
                command.ActorRoles,
                role.Permissions,
                PrivilegePossession.PermanentRoles,
                cancellationToken))
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Forbidden,
                "You can only approve access to permissions you hold permanently.",
                ErrorCodes.PrivilegeEscalation);
        }

        var decider = await accountService.FindByIdAsync(command.ActorUserId);

        if (!request.Approve(
                command.ActorUserId, decider?.Email, AccessRequestRules.NormalizeNote(command.Note), command.Hours, now)
            || !await requests.TrySaveChangesAsync(cancellationToken))
        {
            return AccessRequestRules.NotPending();
        }

        await versions.IncrementForUserAsync(request.RequesterId, cancellationToken);

        return Result<AccessRequestDto>.Success(
            AccessRequestRules.ToDto(request, now, command.PendingExpirationHours, role.Permissions));
    }
}
