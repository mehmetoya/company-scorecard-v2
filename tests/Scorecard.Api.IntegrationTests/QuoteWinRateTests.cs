using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// Spec 0004 AC-1, AC-2: the win rate on Teklif Hattı. Each test has its own database and works in
/// Kuzey, whose seed has no closed quote, so every count below is exact.
/// </summary>
[Trait("Category", "Integration")]
public sealed class QuoteWinRateTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task ThreeOfFive_IsSixtyPercent_DraftAbandonedIsLeftOut()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        for (var i = 0; i < 3; i++)
        {
            await owner.ClosedAsync(api, "Won");
        }

        await owner.ClosedAsync(api, "Lost", "Price");
        await owner.ClosedAsync(api, "Abandoned");
        var draft = await owner.DraftAsync(api);
        await (await owner.CloseAsync(draft.Id, draft.Version, "Abandoned")).ReadQuoteAsync();

        var rate = (await owner.PipelineAsync()).WinRate;

        Assert.Equal((3, 5, 60), (rate.Won, rate.Decided, rate.Percent));
        Assert.Equal((1, 1), (rate.Lost, rate.Abandoned));
    }

    [Fact]
    public async Task NothingDecided_HasNoPercent()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        await owner.SentAsync(api);
        var draft = await owner.DraftAsync(api);
        await (await owner.CloseAsync(draft.Id, draft.Version, "Abandoned")).ReadQuoteAsync();

        var rate = (await owner.PipelineAsync()).WinRate;

        Assert.Equal((0, 0, null), (rate.Won, rate.Decided, rate.Percent));
        Assert.All(rate.LossReasons, r => Assert.Equal(0, r.Count));
    }

    [Fact]
    public async Task TwelveMonthWindow_MovesWithTheTenantsDay()
    {
        // Won on 20 December, lost in the first minute of the 21st: in UTC both are the 20th.
        await (await api.SignedInClientAsync(Seed.KuzeyOwner)).ClosedAsync(api, "Won");
        api.MoveTo(new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Unspecified));
        await (await api.SignedInClientAsync(Seed.KuzeyOwner)).ClosedAsync(api, "Lost", "Timing");

        async Task<(int Won, int Decided, int? Percent)> RateAt(DateTime istanbul)
        {
            api.MoveTo(istanbul);
            var rate = (await (await api.SignedInClientAsync(Seed.KuzeyOwner)).PipelineAsync()).WinRate;
            return (rate.Won, rate.Decided, rate.Percent);
        }

        Assert.Equal((1, 2, 50), await RateAt(new DateTime(2027, 12, 19, 23, 59, 0, DateTimeKind.Unspecified)));
        Assert.Equal((0, 1, 0), await RateAt(new DateTime(2027, 12, 20, 0, 0, 0, DateTimeKind.Unspecified)));
        Assert.Equal((0, 1, 0), await RateAt(new DateTime(2027, 12, 20, 23, 59, 0, DateTimeKind.Unspecified)));
        Assert.Equal((0, 0, null), await RateAt(new DateTime(2027, 12, 21, 0, 0, 0, DateTimeKind.Unspecified)));
    }

    [Fact]
    public async Task LossReasons_AreCounted()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        foreach (var reason in new[] { "Timing", "Price", "Other", "Price" })
        {
            await owner.ClosedAsync(api, "Lost", reason);
        }

        var rate = (await owner.PipelineAsync()).WinRate;

        Assert.Equal([new("Price", 2), new("Competitor", 0), new("Timing", 1), new("Other", 1)], rate.LossReasons);
        Assert.Equal((0, 4, 0), (rate.Won, rate.Lost, rate.Percent));
    }

    [Fact]
    public async Task Sales_SeesOwnRate_FinanceAndOwnerSeeAll()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var sales = await api.SignedInClientAsync(Seed.KuzeySales);
        var finance = await api.SignedInClientAsync(Seed.KuzeyFinance);
        await sales.ClosedAsync(api, "Won");
        await owner.ClosedAsync(api, "Lost", "Competitor");

        var own = (await sales.PipelineAsync()).WinRate;
        Assert.Equal((1, 1, 100), (own.Won, own.Decided, own.Percent));
        Assert.All(own.LossReasons, r => Assert.Equal(0, r.Count));
        foreach (var reader in new[] { owner, finance })
        {
            var all = (await reader.PipelineAsync()).WinRate;
            Assert.Equal((1, 2, 50), (all.Won, all.Decided, all.Percent));
            Assert.Equal(1, Assert.Single(all.LossReasons, r => r.Reason == "Competitor").Count);
        }
    }

    [Fact]
    public async Task Filters_DoNotChangeTheRate()
    {
        var owner = await api.SignedInClientAsync(Seed.KuzeyOwner);
        await owner.ClosedAsync(api, "Won");

        var filtered = await owner.PipelineAsync("?status=open&q=bulunmaz");

        Assert.Empty(filtered.Items);
        Assert.Equal((1, 1, 100), (filtered.WinRate.Won, filtered.WinRate.Decided, filtered.WinRate.Percent));
    }
}
