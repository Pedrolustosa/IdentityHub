using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record AuditLogDto(
    Guid Id,
    DateTime OccurredAt,
    AuditAction Action,
    string? ActorEmail,
    string? TargetEmail,
    string? IpAddress,
    string? UserAgent,
    string? Details,
    bool Succeeded,
    long? Sequence = null,
    string? Hash = null);
