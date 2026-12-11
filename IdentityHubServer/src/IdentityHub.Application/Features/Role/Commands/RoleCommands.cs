namespace IdentityHub.Application.Features.Role.Commands;

public record CreateRoleCommand(
    string Name, string? Description, string ActorUserId, string? UserAgent, string? IpAddress);

public record UpdateRoleCommand(
    string RoleId, string Name, string? Description, string ActorUserId, string? UserAgent, string? IpAddress);

public record SetRolePermissionsCommand(
    string RoleId,
    IReadOnlyList<string> Permissions,
    string ActorUserId,
    IReadOnlyList<string> ActorRoles,
    string? UserAgent,
    string? IpAddress);

public record DeleteRoleCommand(string RoleId, string ActorUserId, string? UserAgent, string? IpAddress);
