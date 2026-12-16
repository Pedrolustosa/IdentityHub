using System.Diagnostics;
using IdentityHub.Api.Extensions;
using Microsoft.AspNetCore.Diagnostics;

namespace IdentityHub.Api.Observability;

public class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    private const string UnmatchedRoute = "(unmatched)";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(HealthEndpointExtensions.BasePath))
        {
            await next(context);
            return;
        }

        var start = Stopwatch.GetTimestamp();

        try
        {
            await next(context);
        }
        finally
        {
            Write(context, Stopwatch.GetElapsedTime(start));
        }
    }

    private void Write(HttpContext context, TimeSpan elapsed)
    {
        var status = context.Response.StatusCode;
        var endpoint = context.GetEndpoint() ?? context.Features.Get<IExceptionHandlerFeature>()?.Endpoint;

        if (endpoint is null && status < StatusCodes.Status400BadRequest)
        {
            return;
        }

        var level = status switch
        {
            >= StatusCodes.Status500InternalServerError => LogLevel.Error,
            >= StatusCodes.Status400BadRequest => LogLevel.Warning,
            _ => LogLevel.Information
        };

        logger.Log(
            level,
            "HTTP_REQUEST method={Method} route={Route} status={StatusCode} durationMs={DurationMs} correlationId={CorrelationId}",
            context.Request.Method,
            (endpoint as RouteEndpoint)?.RoutePattern.RawText ?? UnmatchedRoute,
            status,
            Math.Round(elapsed.TotalMilliseconds, 1),
            CorrelationIdMiddleware.Find(context));
    }
}
