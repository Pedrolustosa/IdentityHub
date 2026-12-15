namespace IdentityHub.Application.Features.TwoFactor.Commands;

public record SetupTwoFactorCommand(string UserId, string? UserAgent, string? IpAddress);

public record EnableTwoFactorCommand(
    string UserId, Guid? SessionId, string Code, string? UserAgent, string? IpAddress);

public record DisableTwoFactorCommand(
    string UserId, Guid? SessionId, string Password, string Code, string? UserAgent, string? IpAddress);

public record RegenerateRecoveryCodesCommand(
    string UserId, Guid? SessionId, string Code, string? UserAgent, string? IpAddress);
