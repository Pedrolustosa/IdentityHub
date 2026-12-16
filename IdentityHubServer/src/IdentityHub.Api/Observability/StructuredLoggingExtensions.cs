using System.Diagnostics;

namespace IdentityHub.Api.Observability;

public static class StructuredLoggingExtensions
{
    private const string AspNetCoreSource = "Microsoft.AspNetCore";
    private const string RawPathScopeCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";

    private const string EventLogProvider = "Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider";

    private static readonly Lazy<ActivityListener> TraceListener = new(() =>
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == AspNetCoreSource,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.PropagationData
        };

        ActivitySource.AddActivityListener(listener);

        return listener;
    });

    public static void AddStructuredLogging(this WebApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment())
        {
            return;
        }

        _ = TraceListener.Value;

        builder.Services.Configure<LoggerFilterOptions>(options =>
        {
            foreach (var provider in new[] { null, EventLogProvider })
            {
                options.Rules.Add(new LoggerFilterRule(provider, RawPathScopeCategory, LogLevel.None, null));
            }
        });
        builder.Logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });
    }

    public static IServiceCollection AddCorrelatedProblemDetails(this IServiceCollection services)
    {
        return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Extensions["correlationId"] = CorrelationIdMiddleware.Find(context.HttpContext));
    }
}
