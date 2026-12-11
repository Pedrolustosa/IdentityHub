using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class RotateClientSecretCommandHandler(IOidcClientService clients, IAuditService audit)
    : ICommandHandler<RotateClientSecretCommand, OidcClientSecretResponse>
{
    public async Task<Result<OidcClientSecretResponse>> HandleAsync(
        RotateClientSecretCommand command, CancellationToken cancellationToken)
    {
        var existing = await clients.GetAsync(command.Id, cancellationToken);
        var result = await ExecuteAsync(existing, command, cancellationToken);
        var clientId = existing?.ClientId ?? command.Id;

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.OidcClientSecretRotated,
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

    private async Task<Result<OidcClientSecretResponse>> ExecuteAsync(
        OidcClientDto? existing, RotateClientSecretCommand command, CancellationToken cancellationToken)
    {
        if (existing is null)
        {
            return OidcRules.ClientNotFound<OidcClientSecretResponse>();
        }

        if (existing.Type != OidcClientType.Confidential)
        {
            return Result<OidcClientSecretResponse>.Failure(ErrorKind.Validation, "Public clients do not have a secret.");
        }

        var secret = OidcSecretGenerator.Generate();

        return await clients.SetSecretAsync(command.Id, secret, cancellationToken)
            ? Result<OidcClientSecretResponse>.Success(new OidcClientSecretResponse(existing, secret))
            : OidcRules.ClientNotFound<OidcClientSecretResponse>();
    }
}
