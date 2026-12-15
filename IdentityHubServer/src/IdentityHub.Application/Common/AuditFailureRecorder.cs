using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Common;

public class AuditFailureRecorder(IAuditService audit) : IAuditFailureRecorder
{
    public Task RecordAsync(Result result, AuditEntry entry, CancellationToken cancellationToken)
    {
        return result.IsSuccess || result.Code == ErrorCodes.AuditUnavailable
            ? Task.CompletedTask
            : audit.TryRecordAsync(
                entry with { Details = result.FailureDetails(entry.Details), Succeeded = false }, cancellationToken);
    }
}
