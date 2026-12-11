namespace IdentityHub.Application.Abstractions;

public interface IUserAgentParser
{
    string GetDeviceName(string? userAgent);
}
