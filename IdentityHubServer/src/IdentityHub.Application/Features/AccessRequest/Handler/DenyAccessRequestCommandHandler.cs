using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class DenyAccessRequestCommandHandler(
    IAccessRequestRepository requests,
    IAccountService accountService,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures,
    ISecurityMetrics metrics,
    TimeProvider timeProvider) : ICommandHandler<DenyAccessRequestCommand, AccessRequestDto>
{
    public async Task<Result<AccessRequestDto>> HandleAsync(DenyAccessRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await requests.GetAsync(command.RequestId, cancellationToken);

        if (request is null)
        {
            return AccessRequestRules.NotFound();
        }

        var entry = AccessRequestRules.ReviewEntry(
            AuditAction.AccessDenied, command.ActorUserId, request, request.RequestedHours, command.IpAddress, command.UserAgent);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, request, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            metrics.AccessRequestChanged(AccessRequestEvent.Denied);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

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
                $"The note must have {Entity.NoteMinLength} to {Entity.NoteMaxLength} characters.", ErrorCodes.InvalidNoteLength);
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

        var decider = await accountService.FindByIdAsync(command.ActorUserId);

        if (!request.Deny(command.ActorUserId, decider?.Email, note, now)
            || !await requests.TrySaveChangesAsync(cancellationToken))
        {
            return AccessRequestRules.NotPending();
        }

        return Result<AccessRequestDto>.Success(AccessRequestRules.ToDto(request, now, command.PendingExpirationHours));
    }
}
