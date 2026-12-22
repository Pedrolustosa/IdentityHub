using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using ApiKeyEntity = IdentityHub.Domain.Entities.ApiKey;

namespace IdentityHub.Application.Features.ApiKey.Handler;

public class CreateApiKeyCommandHandler(
    IApiKeyRepository apiKeys, IApiKeyGenerator generator, IAuditedTransaction transaction)
    : ICommandHandler<CreateApiKeyCommand, CreateApiKeyResponse>
{
    public Task<Result<CreateApiKeyResponse>> HandleAsync(CreateApiKeyCommand command, CancellationToken cancellationToken)
    {
        return transaction.ExecuteAsync(
            token => ExecuteAsync(command, token),
            created => new AuditEntry(
                AuditAction.ApiKeyCreated, command.UserId, null, null, null,
                command.IpAddress, command.UserAgent, $"{created.ApiKey.Prefix} {created.ApiKey.Name}", true),
            cancellationToken);
    }

    private async Task<Result<CreateApiKeyResponse>> ExecuteAsync(CreateApiKeyCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name?.Trim() ?? string.Empty;

        if (name.Length is < 3 or > 80)
        {
            return Result<CreateApiKeyResponse>.Failure(ErrorKind.Validation, "The name must have between 3 and 80 characters.", ErrorCodes.InvalidApiKeyName);
        }

        if (command.ExpiresInDays is < 1 or > ApiKeyMapping.MaxExpiresInDays)
        {
            return Result<CreateApiKeyResponse>.Failure(ErrorKind.Validation, "The expiration must be between 1 and 365 days.", ErrorCodes.InvalidApiKeyExpiration);
        }

        if (!Enum.IsDefined(command.Scope))
        {
            return Result<CreateApiKeyResponse>.Failure(ErrorKind.Validation, "Invalid scope.", ErrorCodes.InvalidApiKeyScope);
        }

        var now = DateTime.UtcNow;

        if (await apiKeys.CountActiveAsync(command.UserId, now, cancellationToken) >= ApiKeyMapping.MaxActiveKeys)
        {
            return Result<CreateApiKeyResponse>.Failure(
                ErrorKind.Conflict, "You have reached the limit of active API keys.", ErrorCodes.ApiKeyLimitReached);
        }

        if (await apiKeys.ActiveNameExistsAsync(command.UserId, name, now, cancellationToken))
        {
            return Result<CreateApiKeyResponse>.Failure(
                ErrorKind.Conflict, "An active API key with this name already exists.", ErrorCodes.ApiKeyNameInUse);
        }

        var generated = generator.Generate();

        var apiKey = new ApiKeyEntity
        {
            Id = Guid.NewGuid(),
            UserId = command.UserId,
            Name = name,
            Prefix = generated.Prefix,
            KeyHash = generated.Hash,
            Scope = command.Scope,
            CreatedAt = now,
            ExpiresAt = command.ExpiresInDays is { } days ? now.AddDays(days) : null
        };

        await apiKeys.AddAsync(apiKey, cancellationToken);
        await apiKeys.SaveChangesAsync(cancellationToken);

        return Result<CreateApiKeyResponse>.Success(new CreateApiKeyResponse(apiKey.ToDto(now), generated.Key));
    }
}
