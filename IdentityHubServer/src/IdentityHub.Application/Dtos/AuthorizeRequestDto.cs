namespace IdentityHub.Application.Dtos;

public record AuthorizeRequestDto(
    string? ClientId,
    string? RedirectUri,
    string? ResponseType,
    string? Scope,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Prompt,
    string? State);
