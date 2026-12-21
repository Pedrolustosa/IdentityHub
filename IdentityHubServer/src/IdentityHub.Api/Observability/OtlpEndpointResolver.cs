namespace IdentityHub.Api.Observability;

public sealed record OtlpEndpoints(Uri Traces, Uri Metrics);

public static class OtlpEndpointResolver
{
    public const string TracesPath = "v1/traces";
    public const string MetricsPath = "v1/metrics";

    private static readonly string[] SignalSuffixes = [$"/{TracesPath}", $"/{MetricsPath}"];

    public static bool TryResolve(string? endpoint, TelemetryProtocol protocol, out OtlpEndpoints? endpoints)
    {
        endpoints = null;

        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        endpoints = Resolve(uri, protocol);

        return true;
    }

    public static OtlpEndpoints Resolve(Uri endpoint, TelemetryProtocol protocol)
    {
        if (protocol == TelemetryProtocol.Grpc)
        {
            return new OtlpEndpoints(endpoint, endpoint);
        }

        var basePath = BasePath(endpoint.AbsolutePath);

        return new OtlpEndpoints(WithPath(endpoint, basePath + TracesPath), WithPath(endpoint, basePath + MetricsPath));
    }

    private static string BasePath(string path)
    {
        var trimmed = path.TrimEnd('/');
        var suffix = SignalSuffixes.FirstOrDefault(item => trimmed.EndsWith(item, StringComparison.OrdinalIgnoreCase));

        return (suffix is null ? trimmed : trimmed[..^suffix.Length]) + "/";
    }

    private static Uri WithPath(Uri endpoint, string path) => new UriBuilder(endpoint) { Path = path }.Uri;
}
