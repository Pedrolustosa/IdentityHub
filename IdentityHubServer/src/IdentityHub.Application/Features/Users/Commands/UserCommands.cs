namespace IdentityHub.Application.Features.Users.Commands;

public record UpdateProfileCommand(
    string UserId,
    string FullName,
    string? PhoneNumber,
    string? CurrentPassword,
    string? NewPassword,
    string? UserAgent,
    string? IpAddress);

public record AssignRoleCommand(
    string UserId, string Role, string CurrentUserId, bool ActorIsAdmin, string? UserAgent, string? IpAddress);

public record RemoveRoleCommand(
    string UserId, string Role, string CurrentUserId, bool ActorIsAdmin, string? UserAgent, string? IpAddress);

public record SetUserStatusCommand(string UserId, bool IsActive, string CurrentUserId, string? UserAgent, string? IpAddress);

public record UploadAvatarCommand(
    string UserId, Stream Content, long Length, long MaxBytes, string? UserAgent, string? IpAddress);

public record RemoveAvatarCommand(string UserId, string? UserAgent, string? IpAddress);
