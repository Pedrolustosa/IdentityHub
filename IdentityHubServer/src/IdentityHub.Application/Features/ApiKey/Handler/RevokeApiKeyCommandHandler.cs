using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.ApiKey.Handler;

public class RevokeApiKeyCommandHandler(IApiKeyRepository apiKeys, IAuditService audit)
    : ICommandHandler<RevokeApiKeyCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeApiKeyCommand command, CancellationToken cancellationToken)
    {
        var apiKey = await apiKeys.GetForUserAsync(command.Id, command.UserId, cancellationToken);

        if (apiKey is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "API key not found.");
        }

        if (apiKey.IsRevoked)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        apiKey.Revoke(DateTime.UtcNow);
        await apiKeys.SaveChangesAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.ApiKeyRevoked, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, $"{apiKey.Prefix} {apiKey.Name}", true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
