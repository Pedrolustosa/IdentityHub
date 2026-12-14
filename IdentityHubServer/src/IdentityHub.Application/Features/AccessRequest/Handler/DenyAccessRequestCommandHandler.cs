using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class DenyAccessRequestCommandHandler(
    IAccessRequestRepository requests,
    IIdentityService identity,
    IAuditService audit,
    TimeProvider timeProvider) : ICommandHandler<DenyAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(DenyAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null)
        {
            return AccessRequestRules.NotFound();
        }

        var result = await ExecuteAsync(command, request, cancellationToken);

        await AccessRequestRules.RecordAsync(
            audit,
            AuditAction.AccessDenied,
            command.ActorUserId,
            request,
            AccessRequestRules.Details(request.RoleName, request.RequestedHours),
            result,
            command.IpAddress,
            command.UserAgent,
            cancellationToken);

        return result;
    }

    private async Task<Result<AccessRequestDto>> ExecuteAsync(
        DenyAccessRequestCommand command, Entity request, CancellationToken cancellationToken)
    {
        var note = AccessRequestRules.NormalizeNote(command.Note);

        if (note is null || note.Length is < Entity.NoteMinLength or > Entity.NoteMaxLength)
        {
            return Result<AccessRequestDto>.Failure(
                ErrorKind.Validation,
                $"The note must have {Entity.NoteMinLength} to {Entity.NoteMaxLength} characters.");
        }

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

        var decider = await identity.FindByIdAsync(command.ActorUserId);

        request.Deny(command.ActorUserId, decider?.Email, note, now);

        if (!await requests.TrySaveChangesAsync(cancellationToken))
        {
            return AccessRequestRules.NotPending();
        }

        return Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours));
    }
}
