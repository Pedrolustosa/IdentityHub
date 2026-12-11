namespace IdentityHub.Application.Features.Session.Commands;

public record RevokeSessionCommand(string UserId, Guid SessionId);

public record RevokeOtherSessionsCommand(string UserId, Guid? CurrentSessionId);
