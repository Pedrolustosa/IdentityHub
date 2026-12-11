namespace IdentityHub.Application.Features.Users.Commands;

public record UpdateProfileCommand(
    string UserId,
    string FullName,
    string? PhoneNumber,
    string? CurrentPassword,
    string? NewPassword);

public record AssignRoleCommand(string UserId, string Role);

public record RemoveRoleCommand(string UserId, string Role, string CurrentUserId);

public record SetUserStatusCommand(string UserId, bool IsActive, string CurrentUserId);
