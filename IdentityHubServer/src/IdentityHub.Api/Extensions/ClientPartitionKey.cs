using System.Net;
using System.Net.Sockets;

namespace IdentityHub.Api.Extensions;

public static class ClientPartitionKey
{
    public const string Unknown = "unknown";
    public const int DefaultIpv6PrefixLength = 64;
    public const int MinIpv6PrefixLength = 48;
    public const int MaxIpv6PrefixLength = 128;

    public static string From(IPAddress? address, int ipv6PrefixLength = DefaultIpv6PrefixLength)
    {
        if (ipv6PrefixLength is < MinIpv6PrefixLength or > MaxIpv6PrefixLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ipv6PrefixLength),
                $"The IPv6 prefix length must be between {MinIpv6PrefixLength} and {MaxIpv6PrefixLength}.");
        }

        if (address is null)
        {
            return Unknown;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return address.ToString();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return Unknown;
        }

        var bytes = address.GetAddressBytes();

        for (var bit = ipv6PrefixLength; bit < MaxIpv6PrefixLength; bit++)
        {
            bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        }

        return $"{new IPAddress(bytes)}/{ipv6PrefixLength}";
    }
}
