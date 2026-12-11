namespace IdentityHub.Application.Dtos;

public record SessionDto(
    Guid SessionId,
    string DeviceName,
    string? IpAddress,
    DateTime CreatedAt,
    DateTime LastUsedAt,
    bool IsCurrent);
