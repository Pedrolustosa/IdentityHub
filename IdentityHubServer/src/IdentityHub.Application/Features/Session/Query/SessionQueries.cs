namespace IdentityHub.Application.Features.Session.Query;

public record ListSessionsQuery(string UserId, Guid? CurrentSessionId);
