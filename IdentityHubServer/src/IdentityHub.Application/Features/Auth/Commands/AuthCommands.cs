namespace IdentityHub.Application.Features.Auth.Commands;

public record RegisterCommand(
    string FullName,
    string Email,
    string? PhoneNumber,
    string Password,
    string Role,
    string? UserAgent,
    string? IpAddress,
    string Language = "en");

public record LoginCommand(string Email, string Password, string? UserAgent, string? IpAddress);

public record TwoFactorLoginCommand(
    string ChallengeToken,
    string? Code,
    string? RecoveryCode,
    string? UserAgent,
    string? IpAddress);

public record RefreshTokenCommand(string RefreshToken, string? UserAgent, string? IpAddress);

public record LogoutCommand(
    string UserId, string RefreshToken, string? UserAgent, string? IpAddress, Guid? SessionId = null);

public record ForgotPasswordCommand(string Email, string Language, string? UserAgent, string? IpAddress);

public record ChangePasswordCommand(
    string UserId, string CurrentPassword, string NewPassword, string? UserAgent, string? IpAddress);

public record ResetPasswordCommand(string Email, string Token, string NewPassword, string? UserAgent, string? IpAddress);

public record ConfirmEmailCommand(string UserId, string Token, string? UserAgent, string? IpAddress);

public record ResendConfirmationCommand(string Email, string Language, string? UserAgent, string? IpAddress);
