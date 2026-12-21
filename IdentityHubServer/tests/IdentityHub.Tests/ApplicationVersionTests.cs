using IdentityHub.Api.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

public class ApplicationVersionTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3", null)]
    [InlineData("1.2.3-rc.1", "1.2.3-rc.1", null)]
    [InlineData("1.2.3+abcdef", "1.2.3", "abcdef")]
    [InlineData("1.2.3-rc.1+0123456789ABCDEF0123456789abcdef01234567", "1.2.3-rc.1", "0123456")]
    [InlineData("0.0.0-dev+local.build", "0.0.0-dev", null)]
    [InlineData(" 2.0.0 ", "2.0.0", null)]
    [InlineData("", "0.0.0", null)]
    [InlineData(null, "0.0.0", null)]
    public void Parse_SplitsVersionAndShortBuild(string? informational, string version, string? build)
    {
        var parsed = ApplicationVersion.Parse(informational);

        Assert.Equal(version, parsed.Version);
        Assert.Equal(build, parsed.Build);
    }

    [Fact]
    public void Current_ReadsTheApiAssemblyWithoutMetadata()
    {
        var current = ApplicationVersion.Current;

        Assert.Equal(ApplicationVersion.FromAssembly(typeof(ApplicationVersion).Assembly), current);
        Assert.False(string.IsNullOrWhiteSpace(current.Version));
        Assert.DoesNotContain('+', current.Version);
        Assert.True(current.Build is null || current.Build.Length <= 7);
    }

    [Fact]
    public void Startup_LogsAppStartedOnceWithVersionBuildAndEnvironment()
    {
        var captured = new CapturingLoggerProvider();
        using var factory = new ApiTestFactory(
            "Production", configure: services => services.AddSingleton<ILoggerProvider>(captured));
        using var client = factory.CreateHttpsClient();
        var current = ApplicationVersion.Current;

        var started = Assert.Single(captured.Logs, log => log.Message.StartsWith("APP_STARTED", StringComparison.Ordinal));

        Assert.Equal(LogLevel.Information, started.Level);
        Assert.Null(started.Exception);
        Assert.Equal(
            $"APP_STARTED version={current.Version} build={current.Build ?? "none"} environment=Production",
            started.Message);
        Assert.DoesNotContain(Environment.MachineName, started.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(AppContext.BaseDirectory, started.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain('/', started.Message);
        Assert.DoesNotContain('\\', started.Message);
        Assert.DoesNotContain(factory.AdminPassword, started.Message);
    }
}
