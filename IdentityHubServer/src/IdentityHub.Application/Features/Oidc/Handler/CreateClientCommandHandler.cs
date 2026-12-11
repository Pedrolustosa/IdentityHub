using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class CreateClientCommandHandler(IOidcClientService clients, IAuditService audit)
    : ICommandHandler<CreateClientCommand, OidcClientSecretResponse>
{
    public async Task<Result<OidcClientSecretResponse>> HandleAsync(CreateClientCommand command, CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(command, cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcClientCreated,
                command.ActorUserId,
                null,
                null,
                null,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? command.ClientId : result.FailureDetails(command.ClientId),
                result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<OidcClientSecretResponse>> ExecuteAsync(CreateClientCommand command, CancellationToken cancellationToken)
    {
        var validation = OidcRules.ValidateClient(
            command.ClientId,
            command.DisplayName,
            command.Type,
            command.ConsentType,
            command.RedirectUris,
            command.PostLogoutRedirectUris,
            command.AllowedScopes);

        if (!validation.IsSuccess)
        {
            return Result<OidcClientSecretResponse>.Failure(validation.Kind!.Value, validation.Error!, validation.Code);
        }

        if (await clients.FindByClientIdAsync(command.ClientId, cancellationToken) is not null)
        {
            return Result<OidcClientSecretResponse>.Failure(
                ErrorKind.Conflict, "This client id is already in use.", ErrorCodes.ClientIdInUse);
        }

        var secret = command.Type == OidcClientType.Confidential ? OidcSecretGenerator.Generate() : null;
        var client = await clients.CreateAsync(validation.Value!, secret, cancellationToken);

        return Result<OidcClientSecretResponse>.Success(new OidcClientSecretResponse(client, secret));
    }
}
