namespace IdentityHub.Application.Dtos;

public record AccessRiskDto(string Code, string Severity, IReadOnlyList<string> Subjects);
