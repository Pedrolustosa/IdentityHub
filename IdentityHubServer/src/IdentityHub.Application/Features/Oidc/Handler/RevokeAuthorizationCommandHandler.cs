using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class RevokeAuthorizationCommandHandler(IOidcConsentService consents, IAuditService audit)
    : ICommandHandler<RevokeAuthorizationCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeAuthorizationCommand command, CancellationToken cancellationToken)
    {
        var revoked = await consents.RevokeAsync(command.UserId, command.AuthorizationId, cancellationToken);

        if (revoked is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "Authorization not found.");
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcConsentRevoked,
                command.UserId,
                null,
                command.UserId,
                null,
                command.IpAddress,
                command.UserAgent,
                revoked.ClientId,
                true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
