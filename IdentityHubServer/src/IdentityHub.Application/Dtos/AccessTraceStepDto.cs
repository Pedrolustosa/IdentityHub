namespace IdentityHub.Application.Dtos;

public record AccessTraceStepDto(string Role, bool Grants, bool Temporary = false, DateTime? ExpiresAt = null);
