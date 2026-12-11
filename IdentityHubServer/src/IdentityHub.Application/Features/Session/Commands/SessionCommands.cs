namespace IdentityHub.Application.Features.Session.Commands;

public record RevokeSessionCommand(string UserId, Guid SessionId, string? UserAgent, string? IpAddress);

public record RevokeOtherSessionsCommand(string UserId, Guid? CurrentSessionId, string? UserAgent, string? IpAddress);
