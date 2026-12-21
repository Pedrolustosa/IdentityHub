using System.Globalization;
using IdentityHub.Api.Configuration;

namespace IdentityHub.Api.Observability;

public enum TelemetryProtocol
{
    HttpProtobuf,
    Grpc
}

public sealed record TelemetrySettings(
    bool Enabled,
    string ServiceName,
    Uri? Endpoint,
    TelemetryProtocol Protocol,
    bool AllowInsecureEndpoint,
    double TraceSampleRatio,
    int MetricExportIntervalSeconds)
{
    public const string SectionName = "Telemetry";
    public const string DefaultServiceName = "identityhub-api";
    public const double DefaultTraceSampleRatio = 0.1;
    public const int DefaultMetricExportIntervalSeconds = 60;
    public const int MinMetricExportIntervalSeconds = 5;
    public const int MaxMetricExportIntervalSeconds = 300;

    public static readonly TelemetrySettings Disabled = new(
        false,
        DefaultServiceName,
        null,
        TelemetryProtocol.HttpProtobuf,
        false,
        DefaultTraceSampleRatio,
        DefaultMetricExportIntervalSeconds);

    public bool UsesInsecureRemoteEndpoint =>
        Endpoint is { } endpoint && endpoint.Scheme == Uri.UriSchemeHttp && !LocalHost.IsLocal(endpoint);

    public static TelemetrySettings Read(IConfiguration configuration, ICollection<string> problems)
    {
        var section = configuration.GetSection(SectionName);

        if (!ReadBoolean(section, "Enabled", problems))
        {
            return Disabled;
        }

        var serviceName = section["ServiceName"] ?? DefaultServiceName;

        if (string.IsNullOrWhiteSpace(serviceName))
        {
            problems.Add("Telemetry:ServiceName must not be empty.");
        }

        return new TelemetrySettings(
            true,
            serviceName.Trim(),
            ReadEndpoint(section["Otlp:Endpoint"], problems),
            ReadProtocol(section["Otlp:Protocol"], problems),
            ReadBoolean(section, "Otlp:AllowInsecureEndpoint", problems),
            ReadSampleRatio(section["TraceSampleRatio"], problems),
            ReadExportInterval(section["MetricExportIntervalSeconds"], problems));
    }

    private static bool ReadBoolean(IConfigurationSection section, string key, ICollection<string> problems)
    {
        if (section[key] is not { } value)
        {
            return false;
        }

        if (bool.TryParse(value, out var parsed))
        {
            return parsed;
        }

        problems.Add($"Telemetry:{key} must be true or false.");

        return false;
    }

    private static Uri? ReadEndpoint(string? value, ICollection<string> problems)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
        {
            problems.Add(
                "Telemetry:Otlp:Endpoint is required and must be an absolute http or https URL when Telemetry:Enabled is true.");

            return null;
        }

        if (!string.IsNullOrEmpty(endpoint.UserInfo))
        {
            problems.Add(
                "Telemetry:Otlp:Endpoint must not contain a user name or password. "
                + "Send collector credentials with the OTEL_EXPORTER_OTLP_HEADERS environment variable.");

            return null;
        }

        return endpoint;
    }

    private static TelemetryProtocol ReadProtocol(string? value, ICollection<string> problems)
    {
        if (value is null)
        {
            return TelemetryProtocol.HttpProtobuf;
        }

        var name = Enum.GetNames<TelemetryProtocol>()
            .FirstOrDefault(item => string.Equals(item, value.Trim(), StringComparison.OrdinalIgnoreCase));

        if (name is not null && Enum.TryParse<TelemetryProtocol>(name, out var protocol))
        {
            return protocol;
        }

        problems.Add("Telemetry:Otlp:Protocol must be HttpProtobuf or Grpc.");

        return TelemetryProtocol.HttpProtobuf;
    }

    private static double ReadSampleRatio(string? value, ICollection<string> problems)
    {
        if (value is null)
        {
            return DefaultTraceSampleRatio;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio)
            && ratio is >= 0 and <= 1)
        {
            return ratio;
        }

        problems.Add("Telemetry:TraceSampleRatio must be a number between 0 and 1.");

        return DefaultTraceSampleRatio;
    }

    private static int ReadExportInterval(string? value, ICollection<string> problems)
    {
        if (value is null)
        {
            return DefaultMetricExportIntervalSeconds;
        }

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= MinMetricExportIntervalSeconds and <= MaxMetricExportIntervalSeconds)
        {
            return seconds;
        }

        problems.Add(
            $"Telemetry:MetricExportIntervalSeconds must be a whole number between {MinMetricExportIntervalSeconds} "
            + $"and {MaxMetricExportIntervalSeconds}.");

        return DefaultMetricExportIntervalSeconds;
    }
}
