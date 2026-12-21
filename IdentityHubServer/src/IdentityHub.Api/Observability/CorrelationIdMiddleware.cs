using System.Diagnostics;
using System.Text.RegularExpressions;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Api.Observability;

public partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";

    private static readonly object ItemKey = new();

    public static string? Find(HttpContext context) => context.Items[ItemKey] as string;

    public async Task InvokeAsync(HttpContext context)
    {
        var received = context.Request.Headers[HeaderName].ToString();
        var correlationId = ValidId().IsMatch(received)
            ? SanitizeForLogging(received)
            : Guid.NewGuid().ToString();

        context.Items[ItemKey] = correlationId;

        if (Activity.Current is { IsAllDataRequested: true } activity)
        {
            activity.SetTag(IdentityHubTelemetry.CorrelationIdTag, correlationId);
        }
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;

            return Task.CompletedTask;
        });

        using (logger.BeginScope(
            "CorrelationId={CorrelationId} TraceId={TraceId}", correlationId, Activity.Current?.TraceId.ToString()))
        {
            await next(context);
        }
    }

    private static string SanitizeForLogging(string value) =>
        value.Replace("\r", string.Empty).Replace("\n", string.Empty);

    [GeneratedRegex(@"^[A-Za-z0-9_.-]{1,64}\z")]
    private static partial Regex ValidId();
}
