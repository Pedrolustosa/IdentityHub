using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class DeleteClientCommandHandler(IOidcClientService clients, IAuditService audit)
    : ICommandHandler<DeleteClientCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteClientCommand command, CancellationToken cancellationToken)
    {
        var existing = await clients.GetAsync(command.Id, cancellationToken);
        var result = existing is not null && await clients.DeleteAsync(command.Id, cancellationToken)
            ? Result<Unit>.Success(Unit.Value)
            : OidcRules.ClientNotFound<Unit>();
        var clientId = existing?.ClientId ?? command.Id;

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcClientDeleted,
                command.ActorUserId,
                null,
                null,
                null,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? clientId : result.FailureDetails(clientId),
                result.IsSuccess),
            cancellationToken);

        return result;
    }
}
