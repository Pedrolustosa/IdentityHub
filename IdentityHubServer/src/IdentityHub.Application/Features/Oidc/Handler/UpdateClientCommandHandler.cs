using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class UpdateClientCommandHandler(IOidcClientService clients, IAuditService audit)
    : ICommandHandler<UpdateClientCommand, OidcClientDto>
{
    public async Task<Result<OidcClientDto>> HandleAsync(UpdateClientCommand command, CancellationToken cancellationToken)
    {
        var existing = await clients.GetAsync(command.Id, cancellationToken);
        var result = await ExecuteAsync(existing, command, cancellationToken);
        var clientId = existing?.ClientId ?? command.Id;

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcClientUpdated,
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

    private async Task<Result<OidcClientDto>> ExecuteAsync(
        OidcClientDto? existing, UpdateClientCommand command, CancellationToken cancellationToken)
    {
        if (existing is null)
        {
            return OidcRules.ClientNotFound<OidcClientDto>();
        }

        var validation = OidcRules.ValidateClient(
            existing.ClientId,
            command.DisplayName,
            existing.Type,
            command.ConsentType,
            command.RedirectUris,
            command.PostLogoutRedirectUris,
            command.AllowedScopes);

        if (!validation.IsSuccess)
        {
            return Result<OidcClientDto>.Failure(validation.Kind!.Value, validation.Error!, validation.Code);
        }

        var updated = await clients.UpdateAsync(command.Id, validation.Value!, cancellationToken);

        return updated is null ? OidcRules.ClientNotFound<OidcClientDto>() : Result<OidcClientDto>.Success(updated);
    }
}
