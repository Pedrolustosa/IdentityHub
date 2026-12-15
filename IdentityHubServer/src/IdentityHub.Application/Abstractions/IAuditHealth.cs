using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IAuditHealth
{
    AuditStatusResponse GetStatus();
}
