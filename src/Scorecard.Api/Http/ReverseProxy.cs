using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Scorecard.Api.Http;

/// <summary>The proxies in front of the API: addresses ("10.0.0.5") or networks ("10.0.0.0/24").</summary>
internal sealed class ReverseProxyOptions
{
    public const string Section = "ReverseProxy";

    public IReadOnlyList<string> TrustedProxies { get; init; } = [];
}

/// <summary>
/// The client's address behind a reverse proxy (B-13; docs/security.md). X-Forwarded-For is read only
/// from a configured proxy; with none configured the header means nothing. The framework's own defaults
/// (loopback is trusted) and its switch that trusts everybody (ASPNETCORE_FORWARDEDHEADERS_ENABLED) are
/// both overridden here, because anyone could then choose the address the limits and records see.
/// </summary>
internal static class ReverseProxy
{
    public static IServiceCollection AddReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ReverseProxyOptions.Section);
        services.AddOptions<ReverseProxyOptions>()
            .Bind(section)
            // The binder reads one plain value as an empty list, so the proxy would be ignored without a word.
            .Validate(
                _ => string.IsNullOrEmpty(section[nameof(ReverseProxyOptions.TrustedProxies)]),
                "ReverseProxy:TrustedProxies is a list: give each entry its index (ReverseProxy__TrustedProxies__0).")
            .Validate(
                o => o.TrustedProxies.All(p => Parse(p) is not null),
                "ReverseProxy:TrustedProxies takes IP addresses and networks (10.0.0.5, 10.0.0.0/24); a network of every address, or of every IPv4 address as IPv6, is refused.")
            .ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>().PostConfigure<IOptions<ReverseProxyOptions>>((o, proxy) =>
        {
            o.KnownProxies.Clear();
            o.KnownIPNetworks.Clear();
            foreach (var trusted in proxy.Value.TrustedProxies)
            {
                o.KnownIPNetworks.Add(Parse(trusted)!.Value);
            }

            // Empty lists mean "trust everybody" to the framework, so without a proxy no header is read.
            o.ForwardedHeaders = o.KnownIPNetworks.Count > 0 ? ForwardedHeaders.XForwardedFor : ForwardedHeaders.None;

            // Walk back through the trusted proxies, however many, and stop at the first other address.
            o.ForwardLimit = null;
        });
        return services;
    }

    /// <summary>On a dual-stack socket an IPv4 client may arrive as ::ffff:a.b.c.d: that network is every IPv4 address.</summary>
    private static readonly IPNetwork AllMappedIPv4 = IPNetwork.Parse("::ffff:0:0/96");

    private static bool CoversEverybody(IPNetwork network) =>
        network.PrefixLength == 0
        || (network.BaseAddress.AddressFamily == AllMappedIPv4.BaseAddress.AddressFamily
            && network.PrefixLength <= AllMappedIPv4.PrefixLength
            && network.Contains(AllMappedIPv4.BaseAddress));

    private static IPNetwork? Parse(string value)
    {
        if (IPAddress.TryParse(value, out var address))
        {
            return new IPNetwork(address, address.GetAddressBytes().Length * 8);
        }

        return IPNetwork.TryParse(value, out var network) && !CoversEverybody(network) ? network : null;
    }
}
