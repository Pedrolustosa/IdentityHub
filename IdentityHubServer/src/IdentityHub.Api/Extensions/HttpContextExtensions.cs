using System.Net;

namespace IdentityHub.Api.Extensions;

public static class HttpContextExtensions
{
    public static string? GetClientIp(this HttpContext context)
    {
        return Normalize(context.Connection.RemoteIpAddress);
    }

    public static string? Normalize(IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return IPAddress.Loopback.ToString();
        }

        return new IPAddress(address.GetAddressBytes()).ToString();
    }
}
