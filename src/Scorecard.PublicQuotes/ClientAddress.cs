using System.Net;
using System.Net.Sockets;

namespace Scorecard.PublicQuotes;

/// <summary>A client's address as it is recorded and as it is counted (docs/security.md, rate limit).</summary>
public static class ClientAddress
{
    private const string Unknown = "unknown";

    /// <summary>The whole address, for records. An IPv4 client on a dual-stack socket reads as IPv4.</summary>
    public static string Text(IPAddress? address) => Plain(address)?.ToString() ?? Unknown;

    /// <summary>
    /// What a limit per address counts by. One IPv6 customer owns a whole /64 and can pick a new address
    /// in it for every request, so its network is counted.
    /// </summary>
    public static string Partition(IPAddress? address)
    {
        if (Plain(address) is not { AddressFamily: AddressFamily.InterNetworkV6 } v6)
        {
            return Text(address);
        }

        var bytes = v6.GetAddressBytes();
        bytes.AsSpan(8).Clear();
        return $"{new IPAddress(bytes)}/64";
    }

    private static IPAddress? Plain(IPAddress? address) => address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;
}
