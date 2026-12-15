using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IAuditIntegrityVerifier
{
    Task<AuditVerificationResponse> VerifyAsync(CancellationToken cancellationToken);
}
