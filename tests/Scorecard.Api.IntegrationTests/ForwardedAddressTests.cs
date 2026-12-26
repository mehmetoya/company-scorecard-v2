using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>B-13: the client's address behind a reverse proxy; X-Forwarded-For counts only from a configured proxy.</summary>
[Trait("Category", "Integration")]
public sealed class ForwardedAddressTests
{
    private const string Proxy = "10.0.0.5";
    private const string FirstClient = "198.51.100.1";
    private const string SecondClient = "198.51.100.2";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("10.0.0.0/24")]
    public async Task TrustedProxy_EachClientHasItsOwnLimit(string trusted)
    {
        await using var api = await StartAsync(new ProxiedApi(1, trusted));

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], await TwiceAsync(() => OpenAsync(api, Proxy, FirstClient)));
        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, Proxy, SecondClient));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.TooManyRequests], await TwiceAsync(() => LoginAsync(api, Proxy, FirstClient)));
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(api, Proxy, SecondClient));
    }

    [Fact]
    public async Task UntrustedSender_HeaderIsIgnored()
    {
        await using var api = await StartAsync(new ProxiedApi(1, Proxy));

        // The sender is not the proxy: a made-up address per request must not buy a new window.
        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, "203.0.113.50", FirstClient));
        Assert.Equal(HttpStatusCode.TooManyRequests, await OpenAsync(api, "203.0.113.50", SecondClient));
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(api, "203.0.113.50", FirstClient));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(api, "203.0.113.50", SecondClient));
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("127.0.0.1")] // the framework trusts loopback by default
    public async Task NothingConfigured_HeaderIsIgnored(string sender)
    {
        await using var api = await StartAsync(new ProxiedApi(1, trusted: null));

        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, sender, FirstClient));
        Assert.Equal(HttpStatusCode.TooManyRequests, await OpenAsync(api, sender, SecondClient));
    }

    [Theory]
    [InlineData(null, ForwardedHeaders.None, 0)]
    [InlineData(Proxy, ForwardedHeaders.XForwardedFor, 1)]
    public async Task FrameworkSwitch_DoesNotWidenTheTrust(string? trusted, ForwardedHeaders headers, int networks)
    {
        // ASPNETCORE_FORWARDEDHEADERS_ENABLED adds the middleware by itself and trusts everybody.
        await using var api = await StartAsync(new ProxiedApi(1, trusted, frameworkSwitch: "true"));

        var options = api.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Equal((headers, networks, 0), (options.ForwardedHeaders, options.KnownIPNetworks.Count, options.KnownProxies.Count));
    }

    [Fact]
    public async Task AddressTheClientWroteItself_IsNotBelieved()
    {
        // The proxy appends the address it saw; whatever stands to its left came from the client.
        await using var api = await StartAsync(new ProxiedApi(1, Proxy));

        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, Proxy, $"192.0.2.1, {FirstClient}"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await OpenAsync(api, Proxy, $"192.0.2.2, {FirstClient}"));
    }

    [Fact]
    public async Task TwoTrustedProxies_AreBothSkipped()
    {
        await using var api = await StartAsync(new ProxiedApi(1, "10.0.0.0/24"));

        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, Proxy, $"{FirstClient}, 10.0.0.9"));
        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, Proxy, $"{SecondClient}, 10.0.0.9"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await OpenAsync(api, Proxy, $"{SecondClient}, 10.0.0.9"));
    }

    [Fact]
    public async Task ApprovalRecord_HoldsTheClientsAddress()
    {
        await using var api = await StartAsync(new ProxiedApi(100, Proxy));
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);

        using var request = Request(HttpMethod.Post, "/public/quote/approval", Proxy, "2001:db8:1:2:aaaa::1");
        request.Headers.TryAddWithoutValidation("Authorization", $"QuoteKey {link.Key}");
        request.Content = JsonContent.Create(new { revision = 0, name = "Deniz Örnek" });
        Assert.Equal(HttpStatusCode.OK, (await api.CreateHttpsClient(handleCookies: false).SendAsync(request, Ct)).StatusCode);

        // The record keeps the whole address; only the counters look at the network.
        await using var db = api.Db(DevSeed.BoreasId);
        Assert.Equal("2001:db8:1:2:aaaa::1", (await db.QuoteApprovals.SingleAsync(a => a.QuoteId == quote.Id, Ct)).IpAddress);
    }

    [Fact]
    public async Task IPv6_OneNetworkIsOneClient()
    {
        await using var api = await StartAsync(new ProxiedApi(1, trusted: null));

        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, "2001:db8:1:2:aaaa::1", null));
        Assert.Equal(HttpStatusCode.TooManyRequests, await OpenAsync(api, "2001:db8:1:2:bbbb::9", null));
        Assert.Equal(HttpStatusCode.NotFound, await OpenAsync(api, "2001:db8:1:3::1", null));

        Assert.Equal(HttpStatusCode.OK, await LoginAsync(api, "2001:db8:1:2:aaaa::1", null));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(api, "2001:db8:1:2:bbbb::9", null));

        // An IPv4 client on a dual-stack socket is still one IPv4 address.
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(api, $"::ffff:{FirstClient}", null));
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(api, $"::ffff:{SecondClient}", null));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(api, FirstClient, null));
    }

    [Theory]
    [InlineData("proxy.internal")]
    [InlineData("10.0.0.0/99")]
    [InlineData("0.0.0.0/0")]
    [InlineData("::/0")]
    [InlineData("::ffff:0:0/96")]
    [InlineData("::/64")]
    [InlineData("")]
    public void WrongProxyAddress_TheAppDoesNotStart(string trusted)
    {
        var api = new ProxiedApi(1, trusted);

        var error = Assert.ThrowsAny<Exception>(() => api.Services);

        Assert.Contains("ReverseProxy:TrustedProxies", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ListWrittenAsOneValue_TheAppDoesNotStart()
    {
        // ReverseProxy__TrustedProxies=10.0.0.5 without an index binds to an empty list: nobody would be trusted, silently.
        var api = new ProxiedApi(1, trusted: null, listAsValue: Proxy);

        var error = Assert.ThrowsAny<Exception>(() => api.Services);

        Assert.Contains("ReverseProxy:TrustedProxies", error.ToString(), StringComparison.Ordinal);
    }

    private static async Task<HttpStatusCode[]> TwiceAsync(Func<Task<HttpStatusCode>> call) => [await call(), await call()];

    private static async Task<HttpStatusCode> OpenAsync(ApiFactory api, string sender, string? forwardedFor)
    {
        using var request = Request(HttpMethod.Get, "/public/quote", sender, forwardedFor);
        return (await api.CreateHttpsClient(handleCookies: false).SendAsync(request, Ct)).StatusCode;
    }

    private static async Task<HttpStatusCode> LoginAsync(ApiFactory api, string sender, string? forwardedFor)
    {
        using var request = Request(HttpMethod.Post, "/api/auth/login", sender, forwardedFor);
        request.Content = JsonContent.Create(new { email = Seed.BoreasOwner, password = ApiFactory.Password });
        return (await api.CreateHttpsClient(handleCookies: false).SendAsync(request, Ct)).StatusCode;
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string sender, string? forwardedFor)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Test-Ip", sender);
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        return request;
    }

    private static async Task<ProxiedApi> StartAsync(ProxiedApi api)
    {
        await api.InitializeAsync();
        return api;
    }

    private sealed class ProxiedApi(int permits, string? trusted, string? frameworkSwitch = null, string? listAsValue = null) : PublicApi
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string?>
        {
            ["PublicQuotes:IpPermitLimit"] = permits.ToString(CultureInfo.InvariantCulture),
            ["Auth:LoginPermitLimit"] = permits.ToString(CultureInfo.InvariantCulture),
            ["ReverseProxy:TrustedProxies:0"] = trusted,
            ["ReverseProxy:TrustedProxies"] = listAsValue,
            ["ForwardedHeaders_Enabled"] = frameworkSwitch,
        }.Where(s => s.Value is not null).ToDictionary(s => s.Key, s => s.Value!);
    }
}
