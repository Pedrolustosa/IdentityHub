namespace IdentityHub.Application.Features.AccessRequest.Commands;

public record CreateAccessRequestCommand(
    string RequesterId,
    string RoleId,
    int Hours,
    string Reason,
    int MaxPendingPerUser,
    int PendingExpirationHours,
    string? UserAgent,
    string? IpAddress);

public record CancelAccessRequestCommand(
    Guid RequestId,
    string RequesterId,
    int PendingExpirationHours,
    string? UserAgent,
    string? IpAddress);

public record ApproveAccessRequestCommand(
    Guid RequestId,
    int Hours,
    string? Note,
    string ActorUserId,
    IReadOnlyList<string> ActorRoles,
    int PendingExpirationHours,
    string? UserAgent,
    string? IpAddress);

public record DenyAccessRequestCommand(
    Guid RequestId,
    string Note,
    string ActorUserId,
    int PendingExpirationHours,
    string? UserAgent,
    string? IpAddress);

public record RevokeAccessGrantCommand(
    Guid RequestId,
    string? Note,
    string ActorUserId,
    int PendingExpirationHours,
    string? UserAgent,
    string? IpAddress);
