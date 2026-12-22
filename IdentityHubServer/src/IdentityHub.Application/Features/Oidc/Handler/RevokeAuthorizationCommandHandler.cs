using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class RevokeAuthorizationCommandHandler(IOidcConsentService consents, IAuditedTransaction transaction)
    : ICommandHandler<RevokeAuthorizationCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeAuthorizationCommand command, CancellationToken cancellationToken)
    {
        var result = await transaction.ExecuteAsync(
            async token => await consents.RevokeAsync(command.UserId, command.AuthorizationId, token) is { } revoked
                ? Result<OidcAuthorizationDto>.Success(revoked)
                : Result<OidcAuthorizationDto>.Failure(ErrorKind.NotFound, "Authorization not found.", ErrorCodes.OidcAuthorizationNotFound),
            revoked => new AuditEntry(
                AuditAction.OidcConsentRevoked, command.UserId, null, command.UserId, null,
                command.IpAddress, command.UserAgent, revoked.ClientId, true),
            cancellationToken);

        return result.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code!);
    }
}
