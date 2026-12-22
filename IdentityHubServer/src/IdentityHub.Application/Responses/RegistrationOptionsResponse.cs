namespace IdentityHub.Application.Responses;

public record RegistrationOptionsResponse(IReadOnlyList<string> Roles, bool RequireEmailConfirmation, bool Open);
