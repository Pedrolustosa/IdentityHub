using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Handler;

public class RotateOidcKeysCommandHandler(
    IOidcKeyManager keys, IAuditedTransaction transaction, IAuditFailureRecorder failures)
    : ICommandHandler<RotateOidcKeysCommand, OidcKeysResponse>
{
    private const string SystemActor = "system";

    public async Task<Result<OidcKeysResponse>> HandleAsync(
        RotateOidcKeysCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.OidcKeysRotated, command.ActorUserId, command.ActorUserId is null ? SystemActor : null, null, null,
            command.IpAddress, command.UserAgent, null, true);

        using var rotation = await keys.BeginRotationAsync(cancellationToken);

        var result = await transaction.ExecuteAsync(
            _ =>
            {
                rotation.Save();

                return Task.FromResult(Result.Success());
            },
            () => entry,
            cancellationToken);

        await failures.RecordAsync(result, entry, cancellationToken);

        if (!result.IsSuccess)
        {
            return Result<OidcKeysResponse>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        rotation.Apply();

        return Result<OidcKeysResponse>.Success(keys.GetKeys());
    }
}
