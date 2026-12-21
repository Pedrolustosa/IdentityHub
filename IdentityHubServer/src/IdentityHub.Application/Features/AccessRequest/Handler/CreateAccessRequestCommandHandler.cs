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
    IIdentityService identity,
    IAuditService audit,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<CreateAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(CreateAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var role = string.IsNullOrWhiteSpace(command.RoleId)
            ? null
            : await identity.FindRoleByIdAsync(command.RoleId.Trim(), cancellationToken);

        var (result, request) = await ExecuteAsync(command, role, cancellationToken);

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

    private async Task<(Result<AccessRequestDto> Result, Entity? Request)> ExecuteAsync(
        CreateAccessRequestCommand command, RoleDto? role, CancellationToken cancellationToken)
    {
        var reason = command.Reason?.Trim() ?? string.Empty;

        if (reason.Length is < Entity.ReasonMinLength or > Entity.ReasonMaxLength)
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Validation,
                $"The reason must have {Entity.ReasonMinLength} to {Entity.ReasonMaxLength} characters."), null);
        }

        if (role is null)
        {
            return (Result<AccessRequestDto>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound), null);
        }

        if (!AccessRequestRules.IsRequestable(role))
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Validation, "This role cannot be requested temporarily.", ErrorCodes.RoleNotRequestable), null);
        }

        if (command.Hours < Entity.MinHours || command.Hours > role.MaxGrantHours)
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Validation, $"Hours must be between {Entity.MinHours} and {role.MaxGrantHours}."), null);
        }

        var user = await identity.FindByIdAsync(command.RequesterId);

        if (user is null)
        {
            return (Result<AccessRequestDto>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound), null);
        }

        if (user.Roles.Any(name => string.Equals(name, role.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "You already have this role.", ErrorCodes.RoleAlreadyAssigned), null);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var cutoff = AccessRequestRules.PendingCutoff(now, command.PendingExpirationHours);

        if (await requests.HasOpenAsync(user.Id, role.Id, now, cutoff, cancellationToken))
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict,
                "There is already a pending request or an active grant for this role.",
                ErrorCodes.RequestAlreadyOpen), null);
        }

        if (await requests.CountPendingByRequesterAsync(user.Id, cutoff, cancellationToken) >= command.MaxPendingPerUser)
        {
            return (Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "You have too many pending requests.", ErrorCodes.TooManyPending), null);
        }

        var request = new Entity
        {
            Id = Guid.NewGuid(),
            RequesterId = user.Id,
            RequesterEmail = user.Email,
            RoleId = role.Id,
            RoleName = role.Name,
            RequestedHours = command.Hours,
            Reason = reason,
            Status = AccessRequestStatus.Pending,
            CreatedAt = now
        };

        await requests.AddAsync(request, cancellationToken);
        await requests.TrySaveChangesAsync(cancellationToken);

        return (Result<AccessRequestDto>.Success(
            AccessRequestRules.ToDto(request, now, command.PendingExpirationHours)), request);
    }
}
