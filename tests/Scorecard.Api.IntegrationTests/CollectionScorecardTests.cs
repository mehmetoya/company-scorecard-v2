using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-3, AC-4 (BR-5, BR-6; B-10): the actuals and the overdue lines on the scorecard.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionScorecardTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task JanuaryLine_CollectedInFebruary_CountsInFebruary()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("10000", api.OneTime(1));
        api.MoveTo(new DateTime(2027, 2, 3, 10, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        await owner.CollectedAsync(api, job);
        var card = await owner.ScorecardAsync();

        Assert.Equal(("2027 Q1", "10000.00", "10000.00", "10000.00"), (card.QuarterLabel, card.QuarterActual, card.MonthIncome, card.MonthNet));
        Assert.Equal(
            [("2026-09", "0.00"), ("2026-10", "0.00"), ("2026-11", "0.00"), ("2026-12", "0.00"), ("2027-01", "0.00"), ("2027-02", "10000.00")],
            card.LastSixMonths.Select(m => (m.Period, m.Actual)));
        Assert.Equal(("0.00", 0), (card.Overdue, card.OverdueCount));
    }

    [Fact]
    public async Task MarchLine_CollectedInApril_CountsInNextQuarter()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("10000", api.OneTime(3));
        api.MoveTo(new DateTime(2027, 4, 5, 10, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        // Part of it came in on the last day of March, the rest in April: each in its own quarter.
        var part = await owner.CollectedAsync(api, job, "2500.25", new DateOnly(2027, 3, 31));
        await (await owner.CollectAsync(job.Id, part.Version, part.Lines.Single(l => l.IsRemainder).Id, new DateOnly(2027, 4, 1), "7499.75")).ReadCollectedAsync();
        var card = await owner.ScorecardAsync();

        Assert.Equal(("2027 Q2", "7499.75", "7499.75"), (card.QuarterLabel, card.QuarterActual, card.MonthIncome));
        Assert.Equal([("2027-03", "2500.25"), ("2027-04", "7499.75")], card.LastSixMonths.TakeLast(2).Select(m => (m.Period, m.Actual)));
    }

    /// <summary>Spec 0007 AC-8 over real collections: its own suite had to supply them.</summary>
    [Fact]
    public async Task QuarterPercent_FollowsRealCollections()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await (await owner.SaveTargetsAsync(null, TargetCalls.Months((11, "20000"), (12, "10000")))).ReadTargetsAsync();
        var job = await owner.NewJobAsync("20000");

        var part = await owner.CollectedAsync(api, job, "10000.50");
        var third = await owner.ScorecardAsync();
        await (await owner.CollectAsync(job.Id, part.Version, part.Lines.Single(l => l.IsRemainder).Id, api.Today(), "9999.50")).ReadCollectedAsync();
        var twoThirds = await owner.ScorecardAsync();

        Assert.Equal(("30000.00", "10000.50", 33L), (third.QuarterTarget, third.QuarterActual, third.QuarterPercent));
        Assert.Equal(("30000.00", "20000.00", 67L), (twoThirds.QuarterTarget, twoThirds.QuarterActual, twoThirds.QuarterPercent));
    }

    [Fact]
    public async Task CancelledJob_KeepsItsCollectedMoney()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.CollectedAsync(api, await owner.NewJobAsync("1000"), "400");
        await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();

        Assert.Equal("400.00", (await owner.ScorecardAsync()).QuarterActual);
    }

    [Fact]
    public async Task NovemberLine_TurnsOverdueAtOrganizationMidnight()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("10000", api.OneTime(11));
        Assert.Equal("2027-11", job.Lines[0].Period);

        api.MoveTo(new DateTime(2027, 11, 30, 23, 59, 0));
        var lastMinute = await api.SignedInClientAsync(Seed.BoreasViewer);
        var due = await lastMinute.ScorecardAsync();
        Assert.Equal(("0.00", 0, 0), (due.Overdue, due.OverdueCount, due.OverdueItems.Count));

        api.MoveTo(new DateTime(2027, 12, 1, 0, 0, 0));
        var overdue = await lastMinute.ScorecardAsync();
        Assert.Equal(("10000.00", 1), (overdue.Overdue, overdue.OverdueCount));
        Assert.Equal((job.Title, "2027-11", "10000.00", 1), Item(Assert.Single(overdue.OverdueItems)));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        Assert.Equal(1, (await owner.CollectedJobAsync(job.Id)).Lines[0].DaysOverdue);
    }

    [Fact]
    public async Task Overdue_MatchesTheCollectionsList()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var split = await owner.CollectedAsync(api, await owner.NewJobAsync("10000", api.Installments(3)), "1000.50");
        await owner.NewJobAsync("60000");
        api.MoveTo(new DateTime(2027, 2, 25, 9, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var card = await owner.ScorecardAsync();
        var list = await owner.CollectionsAsync("overdue");

        Assert.Equal((list.Total, list.Count), (card.Overdue, card.OverdueCount));
        Assert.Equal(list.Items.Select(i => (i.JobTitle, i.Period, i.Amount, i.DaysOverdue)), card.OverdueItems.Select(Item));
        Assert.Equal(
            [("2026-12", "2332.83", 56), ("2026-12", "60000.00", 56), ("2027-01", "3333.33", 25)],
            card.OverdueItems.Select(i => (i.Period, i.Amount, i.DaysOverdue)));
        Assert.Equal("65666.16", card.Overdue);
        Assert.Equal(split.Title, card.OverdueItems[0].JobTitle);
    }

    [Fact]
    public async Task CancelledJob_IsNotOverdue()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("10000");
        await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();
        api.MoveTo(new DateTime(2027, 1, 20, 9, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var card = await owner.ScorecardAsync();
        Assert.Equal(("0.00", 0, 0), (card.Overdue, card.OverdueCount, card.OverdueItems.Count));
        Assert.Empty((await owner.CollectionsAsync("overdue")).Items);
        Assert.Equal(0, (await owner.CollectedJobAsync(job.Id)).Lines[0].DaysOverdue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnreadOpenEndedJob_IsExtendedBeforeOverdueIsCounted(bool throughScorecard)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("100", api.OpenEnded());

        // Planned through 2027-12; nobody opens the job until February 2028.
        api.MoveTo(new DateTime(2028, 2, 10, 9, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        string total;
        int count;
        if (throughScorecard)
        {
            var card = await owner.ScorecardAsync();
            (total, count) = (card.Overdue, card.OverdueCount);
        }
        else
        {
            var list = await owner.CollectionsAsync("overdue");
            (total, count) = (list.Total, list.Count);
        }

        // December 2026 … January 2028.
        Assert.Equal(("1400.00", 14), (total, count));
    }

    private static (string, string, string, int) Item(OverdueItemDto item) => (item.JobTitle, item.Period, item.Amount, item.DaysOverdue);
}
