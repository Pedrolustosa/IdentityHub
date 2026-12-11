using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record RecentActivityDto(DateTime OccurredAt, AuditAction Action, string? ActorEmail, bool Succeeded);
