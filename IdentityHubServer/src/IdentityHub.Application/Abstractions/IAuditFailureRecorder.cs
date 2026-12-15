using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IAuditFailureRecorder
{
    Task RecordAsync(Result result, AuditEntry entry, CancellationToken cancellationToken);
}
