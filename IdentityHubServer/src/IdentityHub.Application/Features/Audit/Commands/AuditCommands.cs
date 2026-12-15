namespace IdentityHub.Application.Features.Audit.Commands;

public record VerifyAuditCommand(string UserId, string? UserAgent, string? IpAddress);
