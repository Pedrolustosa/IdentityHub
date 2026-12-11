using IdentityHub.Infrastructure.Services;

namespace IdentityHub.Tests;

public class UserAgentParserTests
{
    private readonly UserAgentParser parser = new();

    [Theory]
    [InlineData(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
        "Chrome · Windows")]
    [InlineData(
        "Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Mobile/15E148 Safari/604.1",
        "Safari · iOS")]
    [InlineData(
        "Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0",
        "Firefox · Linux")]
    [InlineData(
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0",
        "Edge · Windows")]
    public void GetDeviceName_RecognizesBrowserAndSystem(string userAgent, string expected)
    {
        Assert.Equal(expected, parser.GetDeviceName(userAgent));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("curl/8.5.0")]
    public void GetDeviceName_WithEmptyOrUnknownInput_ReturnsUnknownDevice(string? userAgent)
    {
        Assert.Equal(UserAgentParser.UnknownDevice, parser.GetDeviceName(userAgent));
    }
}
