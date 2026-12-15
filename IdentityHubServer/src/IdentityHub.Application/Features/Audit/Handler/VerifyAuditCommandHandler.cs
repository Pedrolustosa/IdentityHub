using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Audit.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Audit.Handler;

public class VerifyAuditCommandHandler(IAuditIntegrityVerifier verifier, IAuditService audit)
    : ICommandHandler<VerifyAuditCommand, AuditVerificationResponse>
{
    public async Task<Result<AuditVerificationResponse>> HandleAsync(
        VerifyAuditCommand command, CancellationToken cancellationToken)
    {
        var verification = await verifier.VerifyAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.AuditVerified, command.UserId, null, null, null, command.IpAddress, command.UserAgent,
                verification.Verified
                    ? $"{verification.Checked}"
                    : $"{verification.Reason}: {verification.FirstBrokenSequence}",
                verification.Verified),
            cancellationToken);

        return Result<AuditVerificationResponse>.Success(verification);
    }
}
