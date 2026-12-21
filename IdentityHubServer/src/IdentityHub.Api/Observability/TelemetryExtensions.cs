using System.Diagnostics;
using System.Reflection;
using IdentityHub.Application.Telemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace IdentityHub.Api.Observability;

public static class TelemetryExtensions
{
    public const string DeploymentEnvironmentAttribute = "deployment.environment";

    public static readonly string[] BuiltInMeters =
    [
        "System.Runtime",
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.RateLimiting",
        "Microsoft.AspNetCore.Authentication",
        "System.Net.Http"
    ];

    public static readonly string[] RemovedRequestTags =
        ["url.query", "user_agent.original", "client.address", "client.port"];

    public static IServiceCollection AddIdentityHubTelemetry(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var settings = TelemetrySettings.Read(configuration, new List<string>());

        if (!settings.Enabled
            || settings.Endpoint is null
            || !OtlpEndpointResolver.TryResolve(settings.Endpoint.OriginalString, settings.Protocol, out var endpoints)
            || endpoints is null)
        {
            return services;
        }

        var protocol = settings.Protocol == TelemetryProtocol.Grpc
            ? OtlpExportProtocol.Grpc
            : OtlpExportProtocol.HttpProtobuf;

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(settings.ServiceName, serviceVersion: ServiceVersion(), autoGenerateServiceInstanceId: false)
                .AddAttributes([new KeyValuePair<string, object>(DeploymentEnvironmentAttribute, environment.EnvironmentName)]))
            .WithMetrics(metrics => metrics
                .AddMeter(IdentityHubTelemetry.Name)
                .AddMeter(BuiltInMeters)
                .AddOtlpExporter((exporter, reader) =>
                {
                    exporter.Endpoint = endpoints.Metrics;
                    exporter.Protocol = protocol;
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
                        settings.MetricExportIntervalSeconds * 1000;
                }))
            .WithTracing(tracing => tracing
                .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(settings.TraceSampleRatio)))
                .AddSource(IdentityHubTelemetry.Name)
                .AddAspNetCoreInstrumentation(options =>
                {
                    options.RecordException = false;
                    options.Filter = TelemetryRequestFilter.ShouldTrace;
                    options.EnrichWithHttpRequest = (activity, _) => RemoveRequestTags(activity);
                })
                .AddHttpClientInstrumentation(options => options.RecordException = false)
                .AddOtlpExporter(exporter =>
                {
                    exporter.Endpoint = endpoints.Traces;
                    exporter.Protocol = protocol;
                }));

        return services;
    }

    public static void RemoveRequestTags(Activity activity)
    {
        foreach (var tag in RemovedRequestTags)
        {
            activity.SetTag(tag, null);
        }
    }

    public static string ServiceVersion()
    {
        var assembly = typeof(TelemetryExtensions).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";

        return version.Split('+')[0];
    }
}
