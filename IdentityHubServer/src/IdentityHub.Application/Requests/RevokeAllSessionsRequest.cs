namespace IdentityHub.Application.Requests;

public record RevokeAllSessionsRequest(bool KeepCurrentSession = true);
