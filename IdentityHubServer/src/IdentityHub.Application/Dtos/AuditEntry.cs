using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record AuditEntry(
    AuditAction Action,
    string? ActorUserId,
    string? ActorEmail,
    string? TargetUserId,
    string? TargetEmail,
    string? IpAddress,
    string? UserAgent,
    string? Details,
    bool Succeeded);
