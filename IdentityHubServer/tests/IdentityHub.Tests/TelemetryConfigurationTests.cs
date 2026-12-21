using System.Net;
using IdentityHub.Api.Configuration;
using IdentityHub.Api.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace IdentityHub.Tests;

public class TelemetryConfigurationTests
{
    private static readonly PasswordOptions Policy = new() { RequiredLength = 8 };

    public static TheoryData<string, TelemetryProtocol, string, string> Endpoints => new()
    {
        { "http://localhost:4318", TelemetryProtocol.HttpProtobuf, "http://localhost:4318/v1/traces", "http://localhost:4318/v1/metrics" },
        { "http://localhost:4318/", TelemetryProtocol.HttpProtobuf, "http://localhost:4318/v1/traces", "http://localhost:4318/v1/metrics" },
        { "https://otel.example.test/otlp", TelemetryProtocol.HttpProtobuf, "https://otel.example.test/otlp/v1/traces", "https://otel.example.test/otlp/v1/metrics" },
        { "https://otel.example.test/otlp/", TelemetryProtocol.HttpProtobuf, "https://otel.example.test/otlp/v1/traces", "https://otel.example.test/otlp/v1/metrics" },
        { "https://otel.example.test/otlp/v1/traces", TelemetryProtocol.HttpProtobuf, "https://otel.example.test/otlp/v1/traces", "https://otel.example.test/otlp/v1/metrics" },
        { "https://otel.example.test:8443/v1/metrics/", TelemetryProtocol.HttpProtobuf, "https://otel.example.test:8443/v1/traces", "https://otel.example.test:8443/v1/metrics" },
        { "http://localhost:4317", TelemetryProtocol.Grpc, "http://localhost:4317/", "http://localhost:4317/" },
        { "https://otel.example.test:4317/base/", TelemetryProtocol.Grpc, "https://otel.example.test:4317/base/", "https://otel.example.test:4317/base/" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public void Resolver_BuildsTheAddressOfEachSignal(
        string endpoint, TelemetryProtocol protocol, string traces, string metrics)
    {
        Assert.True(OtlpEndpointResolver.TryResolve(endpoint, protocol, out var resolved));
        Assert.Equal(traces, resolved!.Traces.ToString());
        Assert.Equal(metrics, resolved.Metrics.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("collector:4318")]
    [InlineData("/v1/traces")]
    [InlineData("ftp://otel.example.test")]
    [InlineData("https://user:pass@otel.example.test")]
    public void Resolver_RejectsInvalidEndpoints(string? endpoint)
    {
        Assert.False(OtlpEndpointResolver.TryResolve(endpoint, TelemetryProtocol.HttpProtobuf, out var resolved));
        Assert.Null(resolved);
    }

    [Fact]
    public void Disabled_ValidatesNothing()
    {
        var problems = Problems(
            production: true,
            ("Telemetry:Enabled", "false"),
            ("Telemetry:Otlp:Endpoint", "not a url"),
            ("Telemetry:Otlp:Protocol", "Carrier"),
            ("Telemetry:TraceSampleRatio", "7"),
            ("Telemetry:MetricExportIntervalSeconds", "1"));

        Assert.Empty(problems);
        Assert.Empty(Problems(production: true));
    }

    [Fact]
    public void InvalidEnabledFlag_IsAProblem()
    {
        Assert.Equal(
            "Telemetry:Enabled must be true or false.",
            Assert.Single(Problems(production: false, ("Telemetry:Enabled", "yes"))));
    }

    [Fact]
    public void Enabled_RequiresAnAbsoluteEndpoint()
    {
        Assert.StartsWith(
            "Telemetry:Otlp:Endpoint is required",
            Assert.Single(Problems(production: false, ("Telemetry:Enabled", "true"))));
        Assert.StartsWith(
            "Telemetry:Otlp:Endpoint is required",
            Assert.Single(Problems(production: false, ("Telemetry:Enabled", "true"), ("Telemetry:Otlp:Endpoint", "collector"))));
    }

    [Theory]
    [InlineData("http://otel.example.test:4318", false, true)]
    [InlineData("http://otel.example.test:4318", true, false)]
    [InlineData("http://localhost:4318", false, false)]
    [InlineData("http://127.0.0.1:4318", false, false)]
    [InlineData("http://[::1]:4318", false, false)]
    [InlineData("https://otel.example.test", false, false)]
    public void Production_RequiresHttpsForRemoteCollectors(string endpoint, bool allowInsecure, bool rejected)
    {
        var problems = Problems(
            production: true,
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", endpoint),
            ("Telemetry:Otlp:AllowInsecureEndpoint", allowInsecure ? "true" : "false"));

        Assert.Equal(rejected, problems.Any(problem => problem.Contains("must use https", StringComparison.Ordinal)));
        Assert.Equal(rejected ? 1 : 0, problems.Count);
    }

    [Fact]
    public void Development_AcceptsAnHttpRemoteCollector()
    {
        Assert.Empty(Problems(
            production: false,
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", "http://otel.example.test:4318")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EndpointWithCredentials_IsRejectedWithoutEchoingThem(bool production)
    {
        var problem = Assert.Single(Problems(
            production,
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", "https://collector-user:collector-pass@otel.example.test")));

        Assert.Contains("must not contain a user name or password", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("collector-user", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("collector-pass", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Telemetry:TraceSampleRatio", "-0.1")]
    [InlineData("Telemetry:TraceSampleRatio", "1.5")]
    [InlineData("Telemetry:TraceSampleRatio", "NaN")]
    [InlineData("Telemetry:TraceSampleRatio", "half")]
    [InlineData("Telemetry:MetricExportIntervalSeconds", "4")]
    [InlineData("Telemetry:MetricExportIntervalSeconds", "301")]
    [InlineData("Telemetry:MetricExportIntervalSeconds", "1.5")]
    [InlineData("Telemetry:Otlp:Protocol", "Http")]
    [InlineData("Telemetry:Otlp:AllowInsecureEndpoint", "maybe")]
    [InlineData("Telemetry:ServiceName", " ")]
    public void OutOfRangeValues_AreRejected(string key, string value)
    {
        var problem = Assert.Single(Problems(
            production: false,
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", "http://localhost:4318"),
            (key, value)));

        Assert.StartsWith(key, problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Telemetry:TraceSampleRatio", "0")]
    [InlineData("Telemetry:TraceSampleRatio", "1")]
    [InlineData("Telemetry:TraceSampleRatio", "0.25")]
    [InlineData("Telemetry:MetricExportIntervalSeconds", "5")]
    [InlineData("Telemetry:MetricExportIntervalSeconds", "300")]
    [InlineData("Telemetry:Otlp:Protocol", "grpc")]
    [InlineData("Telemetry:Otlp:Protocol", "HttpProtobuf")]
    public void BoundaryValues_AreAccepted(string key, string value)
    {
        Assert.Empty(Problems(
            production: false,
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", "http://localhost:4318"),
            (key, value)));
    }

    [Fact]
    public void InsecureRemoteEndpoint_ProducesAStableWarningOutsideDevelopment()
    {
        var configuration = Configuration(
            ("Telemetry:Enabled", "true"),
            ("Telemetry:Otlp:Endpoint", "http://otel.example.test:4318"),
            ("Telemetry:Otlp:AllowInsecureEndpoint", "true"));

        Assert.Contains(StartupWarnings.TelemetryInsecureEndpoint, StartupWarnings.Collect(configuration, isDevelopment: false));
        Assert.DoesNotContain(StartupWarnings.TelemetryInsecureEndpoint, StartupWarnings.Collect(configuration, isDevelopment: true));
        Assert.DoesNotContain(
            StartupWarnings.TelemetryInsecureEndpoint,
            StartupWarnings.Collect(
                Configuration(
                    ("Telemetry:Enabled", "true"),
                    ("Telemetry:Otlp:Endpoint", "http://localhost:4318"),
                    ("Telemetry:Otlp:AllowInsecureEndpoint", "true")),
                isDevelopment: false));
        Assert.DoesNotContain(
            StartupWarnings.TelemetryInsecureEndpoint,
            StartupWarnings.Collect(Configuration(("Telemetry:Enabled", "false")), isDevelopment: false));
    }

    [Fact]
    public void Disabled_DoesNotRegisterTheSdk()
    {
        var services = new ServiceCollection();

        services.AddIdentityHubTelemetry(
            Configuration(("Telemetry:Enabled", "false"), ("Telemetry:Otlp:Endpoint", "http://localhost:4318")),
            Environment());

        Assert.Empty(services);
    }

    [Fact]
    public void InvalidConfiguration_DoesNotRegisterTheSdk()
    {
        var services = new ServiceCollection();

        services.AddIdentityHubTelemetry(
            Configuration(("Telemetry:Enabled", "true"), ("Telemetry:Otlp:Endpoint", "collector")),
            Environment());

        Assert.Empty(services);
    }

    [Theory]
    [InlineData("HttpProtobuf")]
    [InlineData("Grpc")]
    public void Enabled_RegistersTheSdkWithoutACollector(string protocol)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(Environment());

        services.AddIdentityHubTelemetry(
            Configuration(
                ("Telemetry:Enabled", "true"),
                ("Telemetry:Otlp:Endpoint", "http://127.0.0.1:9"),
                ("Telemetry:Otlp:Protocol", protocol)),
            Environment());

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<MeterProvider>());
        Assert.NotNull(provider.GetService<TracerProvider>());
    }

    [Fact]
    public void ServiceVersion_UsesApplicationVersionWithoutCommitHash()
    {
        var version = ApplicationVersion.Current.Version;

        Assert.False(string.IsNullOrWhiteSpace(version));
        Assert.DoesNotContain('+', version);
    }

    [Theory]
    [InlineData("GET", "/health/live", null, false)]
    [InlineData("GET", "/health/ready", null, false)]
    [InlineData("GET", "/HEALTH/live", null, false)]
    [InlineData("OPTIONS", "/api/auth/login", "Access-Control-Request-Method", false)]
    [InlineData("GET", "/api/users", "Service-Worker", false)]
    [InlineData("GET", "/ngsw.json", null, false)]
    [InlineData("GET", "/ngsw-worker.js", null, false)]
    [InlineData("OPTIONS", "/api/auth/login", null, true)]
    [InlineData("POST", "/api/auth/login", null, true)]
    [InlineData("GET", "/healthz", null, true)]
    [InlineData("GET", "/api/users/health", null, true)]
    public void RequestFilter_SkipsHealthPreflightAndServiceWorkerRequests(
        string method, string path, string? header, bool traced)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;

        if (header is not null)
        {
            context.Request.Headers[header] = "value";
        }

        Assert.Equal(traced, TelemetryRequestFilter.ShouldTrace(context));
    }

    [Fact]
    public async Task UnreachableCollector_DoesNotAffectRequestsOrHealth()
    {
        await using var factory = new ApiTestFactory(overrides: new Dictionary<string, string?>
        {
            ["Telemetry:Enabled"] = "true",
            ["Telemetry:Otlp:Endpoint"] = "http://127.0.0.1:9",
            ["Telemetry:TraceSampleRatio"] = "1",
            ["Telemetry:MetricExportIntervalSeconds"] = "5"
        });
        using var client = factory.CreateHttpsClient();

        Assert.NotNull(factory.Services.GetService<TracerProvider>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/registration-options")).StatusCode);
    }

    [Fact]
    public async Task DisabledTelemetry_LeavesTheApiWithoutTheSdk()
    {
        await using var factory = new ApiTestFactory();
        using var client = factory.CreateHttpsClient();

        Assert.Null(factory.Services.GetService<TracerProvider>());
        Assert.Null(factory.Services.GetService<MeterProvider>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    private static List<string> Problems(bool production, params (string Key, string Value)[] values)
    {
        var settings = values.ToDictionary(item => item.Key, item => (string?)item.Value);

        return StartupSecurityValidator
            .Validate(new StartupSecurityContext(
                new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), !production, false, Policy))
            .Where(problem => problem.StartsWith("Telemetry:", StringComparison.Ordinal))
            .ToList();
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(item => item.Key, item => (string?)item.Value))
            .Build();

    private static HostingEnvironment Environment() => new() { EnvironmentName = Environments.Production };
}
