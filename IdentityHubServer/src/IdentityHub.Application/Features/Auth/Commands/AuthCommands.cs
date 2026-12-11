using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Commands;

public record RegisterCommand(string FullName, string Email, string? PhoneNumber, string Password, UserRole Role);

public record LoginCommand(string Email, string Password, string? UserAgent, string? IpAddress);

public record RefreshTokenCommand(string RefreshToken, string? UserAgent, string? IpAddress);

public record LogoutCommand(string UserId, string RefreshToken);

public record ForgotPasswordCommand(string Email, string Language);

public record ResetPasswordCommand(string Email, string Token, string NewPassword);
