using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class RevokeAccessGrantCommandHandler(
    IAccessRequestRepository requests,
    IPermissionService permissions,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<RevokeAccessGrantCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(RevokeAccessGrantCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null)
        {
            return AccessRequestRules.NotFound();
        }

        var entry = AccessRequestRules.ReviewEntry(
            AuditAction.AccessRevoked, command.ActorUserId, request, request.GrantedHours ?? request.RequestedHours,
            command.IpAddress, command.UserAgent);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, request, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            permissions.InvalidateUser(request.RequesterId);
            sessions.InvalidateUser(request.RequesterId);
            metrics.AccessRequestChanged(AccessRequestEvent.Revoked);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<AccessRequestDto>> ExecuteAsync(
        RevokeAccessGrantCommand command, Entity request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (!request.IsActive(now))
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "The access grant is not active.", ErrorCodes.RequestNotPending);
        }

        if (!request.Revoke(AccessRequestRules.NormalizeNote(command.Note), now)
            || !await requests.TrySaveChangesAsync(cancellationToken))
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "The access grant is not active.", ErrorCodes.RequestNotPending);
        }

        await versions.IncrementForUserAsync(request.RequesterId, cancellationToken);

        return Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours));
    }
}
