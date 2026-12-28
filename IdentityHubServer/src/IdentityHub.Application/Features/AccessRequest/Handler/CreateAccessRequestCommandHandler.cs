using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class CreateAccessRequestCommandHandler(
    IAccessRequestRepository requests,
    IAccessRequestLock requesterLock,
    IAccountService accountService,
    IRoleService roleService,
    IPermissionService permissions,
    ISessionInvalidator sessions,
    IAuditService audit,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<CreateAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(CreateAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var role = string.IsNullOrWhiteSpace(command.RoleId)
            ? null
            : await roleService.FindRoleByIdAsync(command.RoleId.Trim(), cancellationToken);

        var (result, request, expired) = await ExecuteAsync(command, role, cancellationToken);

        foreach (var item in expired)
        {
            await AccessRequestExpiration.CompleteAsync(item, permissions, sessions, audit, metrics, cancellationToken);
        }

        if (result.IsSuccess)
        {
            metrics.AccessRequestChanged(AccessRequestEvent.Created);
        }

        await AccessRequestRules.RecordAsync(
            audit,
            AuditAction.AccessRequested,
            command.RequesterId,
            request,
            AccessRequestRules.Details(role?.Name ?? command.RoleId, command.Hours),
            result,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        return result;
    }

    private async Task<Outcome> ExecuteAsync(
        CreateAccessRequestCommand command, RoleDto? role, CancellationToken cancellationToken)
    {
        var reason = command.Reason?.Trim() ?? string.Empty;

        if (reason.Length is < Entity.ReasonMinLength or > Entity.ReasonMaxLength)
        {
            return Rejected(
                ErrorKind.Validation,
                $"The reason must have {Entity.ReasonMinLength} to {Entity.ReasonMaxLength} characters.",
                ErrorCodes.InvalidReasonLength);
        }

        if (role is null)
        {
            return Rejected(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        if (!AccessRequestRules.IsRequestable(role))
        {
            return Rejected(
                ErrorKind.Validation, "This role cannot be requested temporarily.", ErrorCodes.RoleNotRequestable);
        }

        if (command.Hours < Entity.MinHours || command.Hours > role.MaxGrantHours)
        {
            return Rejected(
                ErrorKind.Validation,
                $"Hours must be between {Entity.MinHours} and {role.MaxGrantHours}.",
                ErrorCodes.InvalidGrantHours);
        }

        var user = await accountService.FindByIdAsync(command.RequesterId);

        if (user is null)
        {
            return Rejected(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        if (user.Roles.Any(name => string.Equals(name, role.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Rejected(ErrorKind.Conflict, "You already have this role.", ErrorCodes.RoleAlreadyAssigned);
        }

        using var held = await requesterLock.AcquireAsync(user.Id, cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cutoff = AccessRequestRules.PendingCutoff(now, command.PendingExpirationHours);

        if (await requests.HasOpenAsync(user.Id, role.Id, now, cutoff, cancellationToken))
        {
            return AlreadyOpen();
        }

        if (await requests.CountPendingByRequesterAsync(user.Id, cutoff, cancellationToken) >= command.MaxPendingPerUser)
        {
            return Rejected(ErrorKind.Conflict, "You have too many pending requests.", ErrorCodes.TooManyPending);
        }

        var request = Entity.Create(
            Guid.NewGuid(), user.Id, user.Email, role.Id, role.Name, command.Hours, reason, now);

        var opening = await requests.TryOpenAsync(request, now, cutoff, cancellationToken);

        return opening.Opened
            ? new Outcome(
                Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours)),
                request,
                opening.Expired)
            : AlreadyOpen();
    }

    private static Outcome AlreadyOpen() => Rejected(
        ErrorKind.Conflict,
        "There is already a pending request or an active grant for this role.",
        ErrorCodes.RequestAlreadyOpen);

    private static Outcome Rejected(ErrorKind kind, string error, string code) =>
        new(Result<AccessRequestDto>.Failure(kind, error, code), null, []);

    private sealed record Outcome(Result<AccessRequestDto> Result, Entity? Request, IReadOnlyList<Entity> Expired);
}
