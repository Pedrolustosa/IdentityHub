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

        // Drops the IPv6 zone index (fe80::1%12), which identifies a local interface, not the client.
        return new IPAddress(address.GetAddressBytes()).ToString();
    }
}
