using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class DeleteClientCommandHandler(
    IOidcClientService clients, IAuditedTransaction transaction, IAuditFailureRecorder failures)
    : ICommandHandler<DeleteClientCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteClientCommand command, CancellationToken cancellationToken)
    {
        var existing = await clients.GetAsync(command.Id, cancellationToken);
        var entry = new AuditEntry(
            AuditAction.OidcClientDeleted, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent,
            existing?.ClientId ?? command.Id, true);

        var result = await transaction.ExecuteAsync(
            async token => existing is not null && await clients.DeleteAsync(command.Id, token)
                ? Result<Unit>.Success(Unit.Value)
                : OidcRules.ClientNotFound<Unit>(),
            _ => entry,
            cancellationToken);

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }
}
