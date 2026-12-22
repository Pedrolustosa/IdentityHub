using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class RotateClientSecretCommandHandler(
    IOidcClientService clients, IAuditedTransaction transaction, IAuditFailureRecorder failures)
    : ICommandHandler<RotateClientSecretCommand, OidcClientSecretResponse>
{
    public async Task<Result<OidcClientSecretResponse>> HandleAsync(
        RotateClientSecretCommand command, CancellationToken cancellationToken)
    {
        var existing = await clients.GetAsync(command.Id, cancellationToken);
        var entry = new AuditEntry(
            AuditAction.OidcClientSecretRotated, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent,
            existing?.ClientId ?? command.Id, true);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(existing, command, token), _ => entry, cancellationToken);

        await failures.RecordAsync(result, entry, cancellationToken);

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
            return Result<OidcClientSecretResponse>.Failure(ErrorKind.Validation, "Public clients do not have a secret.", ErrorCodes.PublicClientWithoutSecret);
        }

        var secret = OidcSecretGenerator.Generate();

        return await clients.SetSecretAsync(command.Id, secret, cancellationToken)
            ? Result<OidcClientSecretResponse>.Success(new OidcClientSecretResponse(existing, secret))
            : OidcRules.ClientNotFound<OidcClientSecretResponse>();
    }
}
