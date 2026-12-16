using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IReadinessReporter
{
    Task<HealthReportResponse> GetAsync(CancellationToken cancellationToken);
}
