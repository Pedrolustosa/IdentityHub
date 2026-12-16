using IdentityHub.Application.Abstractions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace IdentityHub.Api.Extensions;

public static class HealthEndpointExtensions
{
    public const string BasePath = "/health";

    public static void MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(BasePath).AllowAnonymous().DisableRateLimiting().ExcludeFromDescription();

        group.MapGet("/live", () => Respond(nameof(HealthStatus.Healthy)));
        group.MapGet("/ready", async (IReadinessReporter readiness, CancellationToken cancellationToken) =>
            Respond((await readiness.GetAsync(cancellationToken)).Status));
    }

    private static IResult Respond(string status) => Results.Json(
        new { status },
        statusCode: status == nameof(HealthStatus.Unhealthy)
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status200OK);
}
