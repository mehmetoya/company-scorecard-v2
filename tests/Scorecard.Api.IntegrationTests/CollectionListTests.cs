using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-9 (R-7): the four views of the collections list and their totals.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionListTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task EachView_ListsItsLines_WithTotal()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var a = await owner.NewJobAsync("400", api.Installments(4));
        var partly = await owner.CollectedAsync(api, a, "30.50");
        api.MoveTo(new DateTime(2027, 1, 10, 9, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var b = await owner.CollectedAsync(api, await owner.NewJobAsync("1000"), "250");
        await (await owner.CancelJobAsync(b.Id, b.Version)).ReadJobAsync();

        var overdue = await owner.CollectionsAsync("overdue");
        var month = await owner.CollectionsAsync("thisMonth");
        var upcoming = await owner.CollectionsAsync("upcoming");
        var collected = await owner.CollectionsAsync("collected");

        Assert.Equal(("Overdue", "69.50", 1, api.Today()), (overdue.View, overdue.Total, overdue.Count, overdue.Today));
        var item = Assert.Single(overdue.Items);
        Assert.Equal((a.Id, a.Number, a.Title, a.CustomerTitle, "2026-12", 10, true), (item.JobId, item.JobNumber, item.JobTitle, item.CustomerTitle, item.Period, item.DaysOverdue, item.IsRemainder));
        Assert.Equal((await owner.JobAsync(a.Id)).Version, item.JobVersion);

        Assert.Equal(("ThisMonth", "100.00"), (month.View, month.Total));
        Assert.Equal(["2027-01"], month.Items.Select(i => i.Period));
        Assert.Equal(("Upcoming", "200.00"), (upcoming.View, upcoming.Total));
        Assert.Equal(["2027-02", "2027-03"], upcoming.Items.Select(i => i.Period));

        // Latest first; the cancelled job's money did come in, its waiting rest is nowhere.
        Assert.Equal(("Collected", "280.50", 2), (collected.View, collected.Total, collected.Count));
        Assert.Equal([(b.Id, "250.00"), (a.Id, "30.50")], collected.Items.Select(i => (i.JobId, i.Amount)));
        Assert.Equal((new DateOnly(2026, 12, 20), 0, partly.Lines[0].CollectedByName), (collected.Items[1].CollectedOn!.Value, collected.Items[1].DaysOverdue, collected.Items[1].CollectedByName));
        Assert.Equal(1, overdue.Items.Concat(month.Items).Concat(upcoming.Items).Concat(collected.Items).GroupBy(i => i.LineId).Max(g => g.Count()));
    }

    [Theory]
    [InlineData("overdue", "Overdue")]
    [InlineData("thisMonth", "ThisMonth")]
    [InlineData("upcoming", "Upcoming")]
    [InlineData("collected", "Collected")]
    [InlineData("bilinmeyen", "Overdue")]
    public async Task EmptyView_IsZero(string view, string expected)
    {
        var list = await (await api.SignedInClientAsync(Seed.BoreasFinance)).CollectionsAsync(view);

        Assert.Equal((expected, "0.00", 0), (list.View, list.Total, list.Count));
        Assert.Empty(list.Items);
    }
}
