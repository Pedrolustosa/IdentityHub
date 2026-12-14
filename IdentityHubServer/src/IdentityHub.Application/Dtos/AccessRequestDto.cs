using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Dtos;

public record AccessRequestDto(
    Guid Id,
    string RequesterId,
    string RequesterEmail,
    string RoleId,
    string RoleName,
    int RequestedHours,
    string Reason,
    AccessRequestStatus Status,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    string? DeciderId,
    string? DeciderEmail,
    string? DecisionNote,
    int? GrantedHours,
    DateTime? GrantStartsAt,
    DateTime? GrantExpiresAt,
    DateTime? EndedAt,
    bool IsActive,
    long? RemainingSeconds,
    IReadOnlyList<string>? Permissions);
