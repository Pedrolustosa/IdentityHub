using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class CancelAccessRequestCommandHandler(
    IAccessRequestRepository requests,
    IAuditService audit,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<CancelAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(CancelAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null || request.RequesterId != command.RequesterId)
        {
            return AccessRequestRules.NotFound();
        }

        var result = await ExecuteAsync(command, request, cancellationToken);

        if (result.IsSuccess)
        {
            metrics.AccessRequestChanged(AccessRequestEvent.Cancelled);
        }

        await AccessRequestRules.RecordAsync(
            audit,
            AuditAction.AccessCancelled,
            command.RequesterId,
            request,
            AccessRequestRules.Details(request.RoleName, request.RequestedHours),
            result,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        return result;
    }

    private async Task<Result<AccessRequestDto>> ExecuteAsync(
        CancelAccessRequestCommand command, Entity request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        if (!request.IsOpenPending(now, command.PendingExpirationHours))
        {
            return AccessRequestRules.NotPending();
        }

        request.Cancel(now);

        if (!await requests.TrySaveChangesAsync(cancellationToken))
        {
            return AccessRequestRules.NotPending();
        }

        return Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours));
    }
}
