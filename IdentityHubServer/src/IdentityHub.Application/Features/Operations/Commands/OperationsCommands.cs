namespace IdentityHub.Application.Features.Operations.Commands;

public record StartBackupCommand(string UserId, string? UserAgent, string? IpAddress);

public record RevokeAllSessionsCommand(
    string UserId, Guid? CurrentSessionId, bool KeepCurrentSession, string? UserAgent, string? IpAddress);
