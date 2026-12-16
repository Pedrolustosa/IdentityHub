namespace IdentityHub.Application.Responses;

public record HealthReportResponse(string Status, DateTime CheckedAtUtc, IReadOnlyList<HealthCheckResponse> Checks);

public record HealthCheckResponse(string Name, string Status, double DurationMs, string? Description);
