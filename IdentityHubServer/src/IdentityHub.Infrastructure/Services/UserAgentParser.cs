using IdentityHub.Application.Abstractions;

namespace IdentityHub.Infrastructure.Services;

public class UserAgentParser : IUserAgentParser
{
    public const string UnknownDevice = "Dispositivo desconhecido";

    private static readonly (string Name, string[] Markers)[] Browsers =
    [
        ("Edge", ["Edg/", "EdgA/", "EdgiOS/"]),
        ("Firefox", ["Firefox/", "FxiOS/"]),
        ("Chrome", ["Chrome/", "CriOS/"]),
        ("Safari", ["Safari/"])
    ];

    private static readonly (string Name, string[] Markers)[] Systems =
    [
        ("iOS", ["iPhone", "iPad", "iPod"]),
        ("Android", ["Android"]),
        ("Windows", ["Windows"]),
        ("macOS", ["Mac OS X", "Macintosh"]),
        ("Linux", ["Linux", "X11"])
    ];

    public string GetDeviceName(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return UnknownDevice;
        }

        var browser = Match(userAgent, Browsers);
        var system = Match(userAgent, Systems);

        return (browser, system) switch
        {
            (not null, not null) => $"{browser} · {system}",
            (not null, null) => browser,
            (null, not null) => system,
            _ => UnknownDevice
        };
    }

    private static string? Match(string userAgent, (string Name, string[] Markers)[] candidates)
    {
        foreach (var (name, markers) in candidates)
        {
            if (markers.Any(marker => userAgent.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                return name;
            }
        }

        return null;
    }
}
