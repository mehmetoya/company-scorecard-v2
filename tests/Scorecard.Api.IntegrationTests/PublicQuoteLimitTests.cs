using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.PublicQuotes;
using Scorecard.PublicQuotes;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0009 AC-7 (R-8): the three limits, each from configuration, answer 429 with Retry-After.</summary>
[Trait("Category", "Integration")]
public sealed class PublicQuoteLimitTests
{
    [Fact]
    public async Task PerIp_Returns429WithRetryAfter()
    {
        await using var api = await StartAsync(new LimitedApi(ip: 3));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync("yok")).StatusCode);
        }

        await AssertLimitedAsync(await api.OpenAsync("yok"), 60);
        await AssertLimitedAsync(await api.ApproveAsync("yok"), 60);
        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync("yok", "198.51.100.9")).StatusCode);
    }

    [Fact]
    public async Task PerKeyPerDay_Returns429WithRetryAfter()
    {
        await using var api = await StartAsync(new LimitedApi(key: 3));
        var (first, second) = await TwoLinksAsync(api);
        await (await api.OpenAsync(first, "198.51.100.1")).ReadPublicAsync();
        await (await api.OpenAsync(first, "198.51.100.2")).ReadPublicAsync();

        // An approval counts as a request too.
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(first, 9)).StatusCode);

        await AssertLimitedAsync(await api.OpenAsync(first, "198.51.100.3"), 86_400);
        await AssertLimitedAsync(await api.ApproveAsync(first), 86_400);
        await (await api.OpenAsync(second)).ReadPublicAsync();
    }

    [Fact]
    public async Task ApprovalsPerHour_Returns429WithRetryAfter()
    {
        await using var api = await StartAsync(new LimitedApi(approvals: 2));
        var (first, second) = await TwoLinksAsync(api);

        // A request without a name is not an attempt; one for a revision nobody showed is.
        Assert.Equal(HttpStatusCode.BadRequest, (await api.ApproveAsync(first, 0, "")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(first, 9)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(first, 9)).StatusCode);

        await AssertLimitedAsync(await api.ApproveAsync(first), 3_600);
        Assert.Equal("Open", (await (await api.OpenAsync(first)).ReadPublicAsync()).State);
        Assert.Equal("Approved", (await (await api.ApproveAsync(second)).ReadPublicAsync()).State);
    }

    [Fact]
    public async Task RetryAfter_IsTheTimeLeft_AndThenItWorksAgain()
    {
        await using var ipLimited = await StartAsync(new LimitedApi(ip: 1));
        await ipLimited.OpenAsync("yok");
        ipLimited.Clock.Advance(TimeSpan.FromSeconds(14.5));
        Assert.Equal(46, RetryAfter(await ipLimited.OpenAsync("yok")));
        ipLimited.Clock.Advance(TimeSpan.FromSeconds(45.5));
        Assert.Equal(HttpStatusCode.NotFound, (await ipLimited.OpenAsync("yok")).StatusCode);

        await using var api = await StartAsync(new LimitedApi(key: 4, approvals: 1));
        var (key, _) = await TwoLinksAsync(api);
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(key, 9)).StatusCode);
        api.Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal(40 * 60, RetryAfter(await api.ApproveAsync(key, 9)));

        // A refused call does not start the hour again.
        api.Clock.Advance(TimeSpan.FromMinutes(40));
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(key, 9)).StatusCode);

        // Three approvals and one view: the day's four are used, 5 hours after the first.
        await (await api.OpenAsync(key)).ReadPublicAsync();
        api.Clock.Advance(TimeSpan.FromHours(4));
        Assert.Equal(19 * 3600, RetryAfter(await api.OpenAsync(key)));
        api.Clock.Advance(TimeSpan.FromHours(19));
        await (await api.OpenAsync(key)).ReadPublicAsync();
    }

    [Fact]
    public async Task ParallelRequests_NeverPassTheLimit()
    {
        await using var api = await StartAsync(new LimitedApi(ip: 5));

        var answers = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => api.OpenAsync("yok")));

        Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.NotFound));
        Assert.Equal(35, answers.Count(a => a.StatusCode == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task ParallelCallsOnOneLink_PassExactlyTheLimit()
    {
        // B-44: without HTTP in between the calls really meet in the counter, so a lost lock shows.
        const int limit = 2_000;
        const int threads = 8;
        await using var api = await StartAsync(new LimitedApi(key: limit));
        var limits = api.Services.GetRequiredService<IPublicQuoteLimits>();

        for (var link = 0; link < 20; link++)
        {
            var id = Guid.NewGuid();
            var passed = 0;
            using var start = new Barrier(threads);
            var workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
            {
                start.SignalAndWait();
                for (var call = 0; call < 4 * limit / threads; call++)
                {
                    if (limits.TakeRequest(id) is null)
                    {
                        Interlocked.Increment(ref passed);
                    }
                }
            })).ToList();
            workers.ForEach(t => t.Start());
            workers.ForEach(t => t.Join());

            Assert.Equal(limit, passed);
        }
    }

    [Fact]
    public async Task Defaults_AreTheSpecs()
    {
        await using var api = await StartAsync(new ApiFactory());

        var limits = api.Services.GetRequiredService<IOptions<PublicQuoteOptions>>().Value;

        Assert.Equal((20, TimeSpan.FromMinutes(1)), (limits.IpPermitLimit, limits.IpWindow));
        Assert.Equal((200, TimeSpan.FromDays(1)), (limits.KeyPermitLimit, limits.KeyWindow));
        Assert.Equal((5, TimeSpan.FromHours(1)), (limits.ApprovalPermitLimit, limits.ApprovalWindow));
        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync("yok")).StatusCode);
        }

        await AssertLimitedAsync(await api.OpenAsync("yok"), 60);
    }

    [Fact]
    public async Task UnknownKeys_AreNotCountedPerKey()
    {
        // Otherwise anyone could fill the server's memory with counters, and an expired key would
        // answer differently from an unknown one (plan 0009, R-8).
        await using var api = await StartAsync(new LimitedApi(key: 1, approvals: 1));
        var unknown = new string('A', 43);

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync(unknown)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await api.ApproveAsync(unknown)).StatusCode);
        }
    }

    private static int RetryAfter(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        return int.Parse(response.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture);
    }

    private static async Task AssertLimitedAsync(HttpResponseMessage response, int windowSeconds)
    {
        Assert.Equal((HttpStatusCode.TooManyRequests, "rate_limited"), (response.StatusCode, await response.CodeAsync()));
        Assert.InRange(int.Parse(response.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture), 1, windowSeconds);
    }

    private static async Task<(string First, string Second)> TwoLinksAsync(ApiFactory api)
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var first = await sales.NewLinkAsync((await sales.SentAsync(api)).Id);
        var second = await sales.NewLinkAsync((await sales.SentAsync(api)).Id);
        return (first.Key, second.Key);
    }

    private static async Task<T> StartAsync<T>(T api)
        where T : ApiFactory
    {
        await api.InitializeAsync();
        return api;
    }

    private sealed class LimitedApi(int ip = 100_000, int key = 100_000, int approvals = 100_000) : PublicApi
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["PublicQuotes:IpPermitLimit"] = ip.ToString(CultureInfo.InvariantCulture),
            ["PublicQuotes:KeyPermitLimit"] = key.ToString(CultureInfo.InvariantCulture),
            ["PublicQuotes:ApprovalPermitLimit"] = approvals.ToString(CultureInfo.InvariantCulture),
        };
    }
}
