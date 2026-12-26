using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Domain.Quotes;

namespace Scorecard.Api.IntegrationTests;

/// <summary>B-34: probing the public endpoints leaves a security event, but not one per request.</summary>
[Trait("Category", "Integration")]
public sealed class PublicAnomalyTests
{
    [Fact]
    public async Task InvalidLinks_AreOneEventPerAddressAndWindow_WithTheirCount()
    {
        await using var api = await StartAsync(new LoggingApi());
        var key = QuoteLinkKey.Create().Value;
        for (var i = 0; i < 3; i++)
        {
            await api.OpenAsync(key);
            await api.ApproveAsync(key);
        }

        await api.OpenAsync(null, "198.51.100.9");
        Assert.Equal([("InvalidLink", PublicApi.ClientIp, 1), ("InvalidLink", "198.51.100.9", 1)], Events(api));

        // The five that were held back are written when the window ends, also when nobody comes back.
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(("InvalidLink", PublicApi.ClientIp, 5), Events(api)[^1]);
        Assert.Equal(3, Events(api).Count);

        // A quiet window writes nothing; the next refusal is a first one again.
        api.Clock.Advance(TimeSpan.FromMinutes(3));
        await api.OpenAsync(key);
        Assert.Equal(("InvalidLink", PublicApi.ClientIp, 1), Events(api)[^1]);
        Assert.Equal(4, Events(api).Count);
        Assert.All(Records(api), r =>
        {
            Assert.Equal((4000, LogLevel.Warning), (r.Id.Id, r.Level));
            Assert.DoesNotContain(key, r.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(QuoteLinkKey.Parse(key)!.Hash, r.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task LimitReached_IsOneEvent_ForTheAddressAndForTheLink()
    {
        await using var perIp = await StartAsync(new LoggingApi(ip: 1));
        for (var i = 0; i < 4; i++)
        {
            await perIp.OpenAsync("yok");
        }

        Assert.Equal([("InvalidLink", PublicApi.ClientIp, 1), ("LimitReached", PublicApi.ClientIp, 1)], Events(perIp));

        await using var perLink = await StartAsync(new LoggingApi(key: 1));
        var sales = await perLink.SignedInClientAsync(Seed.BoreasSales);
        var link = await sales.NewLinkAsync((await sales.SentAsync(perLink)).Id);
        await perLink.OpenAsync(link.Key);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await perLink.OpenAsync(link.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await perLink.ApproveAsync(link.Key)).StatusCode);

        Assert.Equal([("LimitReached", PublicApi.ClientIp, 1)], Events(perLink));
    }

    [Fact]
    public async Task OrdinaryAnswers_LeaveNoEvent()
    {
        await using var api = await StartAsync(new LoggingApi());
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var link = await sales.NewLinkAsync((await sales.SentAsync(api)).Id);

        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(link.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await api.ApproveAsync(link.Key, 0, "")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(link.Key, 9)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.ApproveAsync(link.Key)).StatusCode);

        Assert.Empty(Events(api));
    }

    [Fact]
    public async Task ManyAddresses_CannotFloodTheLog()
    {
        // One IPv6 customer may own thousands of /64 networks: past 1,000 lines in a window the rest share one line.
        await using var api = await StartAsync(new LoggingApi());

        for (var i = 0; i < 1_050; i++)
        {
            await api.OpenAsync("yok", string.Create(CultureInfo.InvariantCulture, $"2001:db8:{i:x}::1"));
        }

        var events = Events(api);
        Assert.Equal(1_001, events.Count);
        Assert.Equal(("InvalidLink", "2001:db8::/64", 1), events[0]);
        Assert.Equal(("InvalidLink", "other", 1), events[^1]);

        // The shared line says how many it stands for, and the next window starts with room again.
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(("InvalidLink", "other", 49), Events(api)[^1]);
        Assert.Equal(1_002, Events(api).Count);
        await api.OpenAsync("yok", "2001:db8:ffff::1");
        Assert.Equal(("InvalidLink", "2001:db8:ffff::/64", 1), Events(api)[^1]);
    }

    [Fact]
    public async Task HeldBackEvents_AreNotTiedToTheRequestThatStartedTheWindow()
    {
        await using var api = await StartAsync(new LoggingApi());
        await api.OpenAsync("yok");
        await api.OpenAsync("yok", "198.51.100.9");
        await api.OpenAsync("yok", "198.51.100.9");
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(("InvalidLink", "198.51.100.9", 1), Events(api)[^1]);
        Assert.NotEmpty(Records(api)[0].Scopes);
        Assert.Empty(Records(api)[^1].Scopes);
    }

    private static List<FakeLogRecord> Records(ApiFactory api) =>
        [.. api.Services.GetFakeLogCollector().GetSnapshot().Where(r => r.Id.Name == "SecurityEvent")];

    private static List<(string Kind, string Client, int Count)> Events(ApiFactory api) =>
        [.. Records(api).Select(r => (Field(r, "Kind"), Field(r, "Client"), int.Parse(Field(r, "Count"), CultureInfo.InvariantCulture)))];

    private static string Field(FakeLogRecord record, string name) => record.StructuredState!.Single(p => p.Key == name).Value!;

    private static async Task<LoggingApi> StartAsync(LoggingApi api)
    {
        await api.InitializeAsync();
        return api;
    }

    private sealed class LoggingApi(int ip = 100_000, int key = 100_000) : PublicApi
    {
        protected override IReadOnlyDictionary<string, string> Settings { get; } = new Dictionary<string, string>
        {
            ["PublicQuotes:IpPermitLimit"] = ip.ToString(CultureInfo.InvariantCulture),
            ["PublicQuotes:KeyPermitLimit"] = key.ToString(CultureInfo.InvariantCulture),
        };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.AddLogging(b => b.AddFakeLogging());
            services.AddSingleton<TimeProvider>(new ContextClock(Clock));
        }
    }

    /// <summary>The fake clock, but its timers run in the context they were created in, as the system's do.</summary>
    private sealed class ContextClock(TimeProvider clock) : TimeProvider
    {
        public override long TimestampFrequency => clock.TimestampFrequency;

        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();

        public override long GetTimestamp() => clock.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var context = ExecutionContext.Capture();
            return clock.CreateTimer(context is null ? callback : s => ExecutionContext.Run(context, x => callback(x), s), state, dueTime, period);
        }
    }
}
