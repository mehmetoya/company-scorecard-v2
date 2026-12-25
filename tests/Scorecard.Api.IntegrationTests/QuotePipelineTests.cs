using System.Globalization;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 AC-5: the pipeline's header, columns, age, expiry flag, filters and Turkish search.</summary>
[Trait("Category", "Integration")]
public sealed class QuotePipelineTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly string[] OpenStatuses = ["Draft", "Sent", "InRevision"];
    private static readonly string[] ClosedStatuses = ["Won", "Lost", "Abandoned"];

    private static decimal Amount(string money) => decimal.Parse(money, CultureInfo.InvariantCulture);

    [Fact]
    public async Task OpenSummary_CountsOnlyOpen()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = (await owner.PipelineAsync()).Summary;

        await owner.DraftAsync(api, "100000");
        var sent = await owner.SentAsync(api, "200000");
        var abandoned = await owner.DraftAsync(api, "300000");
        await (await owner.CloseAsync(abandoned.Id, abandoned.Version, "Abandoned")).ReadQuoteAsync();
        await (await owner.AddRevisionAsync(sent.Id, sent.Version, "250000", api.Today().AddDays(30))).ReadQuoteAsync();

        var pipeline = await owner.PipelineAsync();
        var open = await owner.PipelineAsync("?status=open");
        var closed = await owner.PipelineAsync("?status=closed");

        // Draft 100 000 + current revision 250 000; the abandoned 300 000 does not count.
        Assert.Equal(before.OpenCount + 2, pipeline.Summary.OpenCount);
        Assert.Equal(Amount(before.OpenTotal) + 350_000m, Amount(pipeline.Summary.OpenTotal));

        // The header is exactly the open rows: every closed quote (the seed's lost one too) is left out.
        Assert.Equal(pipeline.Summary.OpenCount, open.Items.Count);
        Assert.Equal(open.Items.Sum(i => Amount(i.Amount)), Amount(pipeline.Summary.OpenTotal));
        Assert.All(open.Items, i => Assert.Contains(i.Status, OpenStatuses));
        Assert.All(closed.Items, i => Assert.Contains(i.Status, ClosedStatuses));
        Assert.Contains(closed.Items, i => i.Id == abandoned.Id);
        Assert.Contains(closed.Items, i => i.Status == "Lost" && i.LossReason == "Price");
        Assert.Equal(pipeline.Items.Count, open.Items.Count + closed.Items.Count);
    }

    [Fact]
    public async Task Age_FromFirstSend_InTenantDays()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sent = await owner.SentAsync(api, validDays: 90);
        var closed = await owner.SentAsync(api, validDays: 90);
        api.Clock.Advance(TimeSpan.FromDays(3));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var draft = await owner.DraftAsync(api, validDays: 90);
        await (await owner.CloseAsync(closed.Id, closed.Version, "Won")).ReadQuoteAsync();

        api.Clock.Advance(TimeSpan.FromDays(18));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var items = (await owner.PipelineAsync()).Items;

        var sentRow = Assert.Single(items, i => i.Id == sent.Id);
        Assert.Equal(21, sentRow.AgeDays);
        Assert.Equal(18, Assert.Single(items, i => i.Id == draft.Id).AgeDays);
        Assert.Null(Assert.Single(items, i => i.Id == closed.Id).AgeDays);

        // S-1's columns: title, number and revision, customer, responsible, amount, status.
        Assert.Equal((sent.Number, 0, sent.Title, sent.CustomerTitle, "Selim Boreas", "100000.00", "Sent"), (sentRow.Number, sentRow.Revision, sentRow.Title, sentRow.CustomerTitle, sentRow.ResponsibleName, sentRow.Amount, sentRow.Status));
    }

    [Fact]
    public async Task Expired_IsFlagged_StatusUnchanged()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var expiring = await owner.SentAsync(api, validDays: 0);
        var later = await owner.SentAsync(api, validDays: 1);
        var closedExpiring = await owner.SentAsync(api, validDays: 0);
        await (await owner.CloseAsync(closedExpiring.Id, closedExpiring.Version, "Lost", "Timing")).ReadQuoteAsync();

        api.Clock.Advance(TimeSpan.FromDays(1));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var items = (await owner.PipelineAsync()).Items;

        var row = Assert.Single(items, i => i.Id == expiring.Id);
        Assert.True(row.Expired);
        Assert.Equal("Sent", row.Status);
        Assert.False(Assert.Single(items, i => i.Id == later.Id).Expired);
        Assert.False(Assert.Single(items, i => i.Id == closedExpiring.Id).Expired);
        Assert.True((await owner.QuoteAsync(expiring.Id)).Expired);
    }

    [Fact]
    public async Task Filters_AndTurkishSearch()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var salesId = await sales.UserIdAsync();
        var isik = await owner.NewCustomerAsync("IŞIK Yapı");
        var isikQuote = await owner.NewQuoteAsync(isik.Id, "Cephe Aydınlatma", "75000", api.Today().AddDays(20));

        var vega = (await owner.PipelineAsync("?q=vega")).Items;
        var vegaUpper = (await owner.PipelineAsync("?q=VEGA")).Items;
        var isikLower = (await owner.PipelineAsync("?q=%C4%B1%C5%9F%C4%B1k")).Items; // "ışık"
        var byNumber = (await owner.PipelineAsync("?q=" + isikQuote.Number.ToLowerInvariant())).Items;
        var byTitle = (await owner.PipelineAsync("?q=AYDINLATMA")).Items;
        var wildcard = (await owner.PipelineAsync("?q=%25")).Items;
        var mine = (await owner.PipelineAsync($"?responsible={salesId}")).Items;

        Assert.NotEmpty(vega);
        Assert.All(vega, i => Assert.Equal("Vega Lojistik", i.CustomerTitle));
        Assert.Equal(vega.Select(i => i.Id), vegaUpper.Select(i => i.Id));
        Assert.Equal([isikQuote.Id], isikLower.Select(i => i.Id));
        Assert.Equal([isikQuote.Id], byNumber.Select(i => i.Id));
        Assert.Equal([isikQuote.Id], byTitle.Select(i => i.Id));
        Assert.Empty(wildcard);
        Assert.NotEmpty(mine);
        Assert.All(mine, i => Assert.Equal(salesId, i.ResponsibleUserId));
        Assert.Contains((await owner.PipelineAsync()).Responsibles, r => r.Id == salesId && r.Name == "Aslı Demir");
    }

    [Fact]
    public async Task Pipeline_IsNeverCached_AndShowsAChangeOnTheNextLoad()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var draft = await owner.DraftAsync(api, "100000");
        await owner.PipelineAsync();
        await (await owner.PutDraftAsync(draft, "123000", api.Today().AddDays(10))).ReadQuoteAsync();

        var response = await owner.GetAsync("/api/quotes", TestContext.Current.CancellationToken);
        var reloaded = await owner.PipelineAsync();

        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("123000.00", Assert.Single(reloaded.Items, i => i.Id == draft.Id).Amount);
    }
}
