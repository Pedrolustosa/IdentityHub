using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.ApiKey.Commands;

public record CreateApiKeyCommand(
    string UserId, string Name, ApiKeyScope Scope, int? ExpiresInDays, string? UserAgent, string? IpAddress);

public record RevokeApiKeyCommand(string UserId, Guid Id, string? UserAgent, string? IpAddress);
