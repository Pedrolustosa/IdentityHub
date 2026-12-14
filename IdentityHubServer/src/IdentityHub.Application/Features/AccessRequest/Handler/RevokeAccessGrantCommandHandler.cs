using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class RevokeAccessGrantCommandHandler(
    IAccessRequestRepository requests,
    IPermissionService permissions,
    IAuditService audit,
    TimeProvider timeProvider) : ICommandHandler<RevokeAccessGrantCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(RevokeAccessGrantCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null)
        {
            return AccessRequestRules.NotFound();
        }

        var result = await ExecuteAsync(command, request, cancellationToken);

        await AccessRequestRules.RecordAsync(
            audit,
            AuditAction.AccessRevoked,
            command.ActorUserId,
            request,
            AccessRequestRules.Details(request.RoleName, request.GrantedHours ?? request.RequestedHours),
            result,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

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

        request.Revoke(AccessRequestRules.NormalizeNote(command.Note), now);

        if (!await requests.TrySaveChangesAsync(cancellationToken))
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Conflict, "The access grant is not active.", ErrorCodes.RequestNotPending);
        }

        permissions.InvalidateUser(request.RequesterId);

        return Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours));
    }
}
