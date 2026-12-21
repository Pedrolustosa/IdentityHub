using IdentityHub.Api.Extensions;

namespace IdentityHub.Api.Observability;

public static class TelemetryRequestFilter
{
    private static readonly string[] ServiceWorkerFiles = ["/ngsw.json", "/ngsw-worker.js"];

    public static bool ShouldTrace(HttpContext context)
    {
        var request = context.Request;

        if (request.Path.StartsWithSegments(HealthEndpointExtensions.BasePath))
        {
            return false;
        }

        if (HttpMethods.IsOptions(request.Method) && request.Headers.ContainsKey("Access-Control-Request-Method"))
        {
            return false;
        }

        if (request.Headers.ContainsKey("Service-Worker"))
        {
            return false;
        }

        var path = request.Path.Value ?? string.Empty;

        return !ServiceWorkerFiles.Any(file => path.EndsWith(file, StringComparison.OrdinalIgnoreCase));
    }
}
