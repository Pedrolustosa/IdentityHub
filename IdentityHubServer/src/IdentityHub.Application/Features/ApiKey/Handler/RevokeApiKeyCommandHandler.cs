using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.ApiKey.Handler;

public class RevokeApiKeyCommandHandler(IApiKeyRepository apiKeys, IAuditedTransaction transaction)
    : ICommandHandler<RevokeApiKeyCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeApiKeyCommand command, CancellationToken cancellationToken)
    {
        var apiKey = await apiKeys.GetForUserAsync(command.Id, command.UserId, cancellationToken);

        if (apiKey is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "API key not found.", ErrorCodes.ApiKeyNotFound);
        }

        if (apiKey.IsRevoked)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        return await transaction.ExecuteAsync(
            async token =>
            {
                if (!apiKey.Revoke(DateTime.UtcNow))
                {
                    return Result<Unit>.Success(Unit.Value);
                }

                await apiKeys.SaveChangesAsync(token);

                return Result<Unit>.Success(Unit.Value);
            },
            _ => new AuditEntry(
                AuditAction.ApiKeyRevoked, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, $"{apiKey.Prefix} {apiKey.Name}", true),
            cancellationToken);
    }
}
