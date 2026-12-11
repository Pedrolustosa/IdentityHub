using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record ApiKeyDto(
    Guid Id,
    string Name,
    string Prefix,
    ApiKeyScope Scope,
    DateTime CreatedAt,
    DateTime? ExpiresAt,
    DateTime? LastUsedAt,
    string? LastUsedIp,
    ApiKeyStatus Status);
