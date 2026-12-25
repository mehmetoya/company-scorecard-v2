using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-5 (R-5, BR-15): the 12 months after the current one, through the API.</summary>
[Trait("Category", "Integration")]
public sealed class ProjectionTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task HandComputedExample_MatchesThroughTheApi()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("1000", api.OpenEnded());
        await owner.NewJobAsync("100", api.Installments(3));
        await owner.NewMonthlyAsync("2026-01-31", "Kira", "800");
        await owner.NewMonthlyAsync("2026-01-01", "Yazılım", "300.50", "2027-02");
        await owner.NewExpenseAsync("2027-02-28", "Pazarlama", "1500");
        await owner.NewExpenseAsync("2026-12-31", "Diğer", "5000");

        var projection = await owner.ProjectionAsync();

        // 100 in three: 33,33 in December (left out), 33,33 in January, 33,34 in February.
        Assert.Equal(12, projection.Months.Count);
        Assert.Equal(
            [
                new("2027-01", "1033.33", "1100.50", "0.00", "-67.17", "-67.17"),
                new("2027-02", "1033.34", "2600.50", "1500.00", "-1567.16", "-1634.33"),
                new("2027-03", "1000.00", "800.00", "0.00", "200.00", "-1434.33"),
            ],
            projection.Months.Take(3));
        Assert.Equal(new("2027-12", "1000.00", "800.00", "0.00", "200.00", "365.67"), projection.Months[^1]);
        Assert.Equal(("12066.67", "11701.00", "365.67"), (projection.TotalIncome, projection.TotalExpense, projection.TotalNet));
        Assert.Equal((new ProjectionBeyondDto("0.00", null, null), "0.00", 0), (projection.Beyond, projection.Overdue, projection.OverdueCount));
    }

    [Fact]
    public async Task CancelledCollectedAndOverdue_AreLeftOut()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var cancelled = await owner.NewJobAsync("7000", api.OneTime(1));
        Assert.Equal(HttpStatusCode.OK, (await owner.CancelJobAsync(cancelled.Id, cancelled.Version)).StatusCode);
        var collected = await owner.NewJobAsync("600", new PlanDto("Installments", api.Month(1), 2));
        await api.MarkCollectedAsync(DevSeed.BoreasId, collected.Lines[0].Id);
        await owner.NewJobAsync("50.25", api.OneTime(-1));
        await owner.NewJobAsync("40", api.OneTime(-2));
        await owner.NewJobAsync("9000", api.OneTime());

        var projection = await owner.ProjectionAsync();

        Assert.Equal(["0.00", "300.00"], projection.Months.Take(2).Select(m => m.Income));
        Assert.Equal(("300.00", "90.25", 2), (projection.TotalIncome, projection.Overdue, projection.OverdueCount));
    }

    /// <summary>The scorecard and the projection read the lines on their own; what is overdue must be one answer.</summary>
    [Fact]
    public async Task Overdue_EqualsTheScorecards()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("1000", api.OpenEnded(-2));
        await owner.NewJobAsync("50.25", api.OneTime(-1));
        await owner.NewJobAsync("9000", api.OneTime());
        await owner.NewJobAsync("800", api.OneTime(1));
        var split = await owner.NewJobAsync("300", api.OneTime(-3));
        await owner.CollectedAsync(api, split, "100.50");
        await owner.CollectedAsync(api, await owner.NewJobAsync("70", api.OneTime(-1)));
        var cancelled = await owner.NewJobAsync("7000", api.OneTime(-1));
        Assert.Equal(HttpStatusCode.OK, (await owner.CancelJobAsync(cancelled.Id, cancelled.Version)).StatusCode);

        // October and November of the open-ended job, 50,25 and the 199,50 left of the split line.
        await BothSayAsync("2249.75", 4);

        // The last day of December changes nothing; the next day December's own lines are overdue too.
        api.MoveTo(new DateTime(2026, 12, 31, 23, 30, 0));
        await BothSayAsync("2249.75", 4);
        api.MoveTo(new DateTime(2027, 1, 1, 0, 30, 0));
        await BothSayAsync("12249.75", 6);

        async Task BothSayAsync(string amount, int count)
        {
            var viewer = await api.SignedInClientAsync(Seed.BoreasViewer);
            var (projection, scorecard) = (await viewer.ProjectionAsync(), await viewer.ScorecardAsync());
            Assert.Equal((amount, count), (scorecard.Overdue, scorecard.OverdueCount));
            Assert.Equal((scorecard.Overdue, scorecard.OverdueCount), (projection.Overdue, projection.OverdueCount));
        }
    }

    [Fact]
    public async Task OpenEndedJob_FillsTheTwelfthMonth()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("1000", api.OpenEnded());

        // Two months later nobody has opened the job: the projection itself brings the plan up to date.
        api.MoveTo(new DateTime(2027, 2, 1, 0, 0, 0));
        var viewer = await api.SignedInClientAsync(Seed.BoreasViewer);
        var projection = await viewer.ProjectionAsync();

        Assert.Equal(("2027-03", "2028-02"), (projection.Months[0].Period, projection.Months[^1].Period));
        Assert.All(projection.Months, m => Assert.Equal("1000.00", m.Income));
        Assert.Equal(("2000.00", "0.00"), (projection.Overdue, projection.Beyond.Amount));
    }

    [Fact]
    public async Task EndedJob_CountsBeyondTwelveMonths()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000", api.OpenEnded());
        Assert.Equal(HttpStatusCode.OK, (await owner.EndJobAsync(job.Id, job.Version, api.Month(15))).StatusCode);
        await owner.NewJobAsync("150000", api.OneTime(17));

        var projection = await owner.ProjectionAsync();

        Assert.Equal("12000.00", projection.TotalIncome);
        Assert.Equal(new ProjectionBeyondDto("153000.00", "2028-01", "2028-05"), projection.Beyond);
    }
}
