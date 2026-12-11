using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IAuditService
{
    Task RecordAsync(AuditEntry entry, CancellationToken cancellationToken);
}
