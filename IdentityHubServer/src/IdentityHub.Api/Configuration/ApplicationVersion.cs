using System.Reflection;

namespace IdentityHub.Api.Configuration;

public sealed record ApplicationVersion(string Version, string? Build)
{
    public const string StartedMessage = "APP_STARTED version={Version} build={Build} environment={Environment}";

    private const int ShortBuildLength = 7;

    public static ApplicationVersion Current { get; } = FromAssembly(typeof(ApplicationVersion).Assembly);

    public static ApplicationVersion FromAssembly(Assembly assembly) => Parse(
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? assembly.GetName().Version?.ToString());

    public static ApplicationVersion Parse(string? informationalVersion)
    {
        var value = informationalVersion?.Trim() ?? string.Empty;
        var separator = value.IndexOf('+');
        var version = separator < 0 ? value : value[..separator];
        var metadata = separator < 0 ? string.Empty : value[(separator + 1)..];

        return new ApplicationVersion(
            version.Length == 0 ? "0.0.0" : version,
            IsCommitHash(metadata) ? metadata[..Math.Min(ShortBuildLength, metadata.Length)].ToLowerInvariant() : null);
    }

    public void LogStarted(ILogger logger, IHostEnvironment environment) =>
        logger.LogInformation(StartedMessage, Version, Build ?? "none", environment.EnvironmentName);

    private static bool IsCommitHash(string value) => value.Length > 0 && value.All(char.IsAsciiHexDigit);
}
