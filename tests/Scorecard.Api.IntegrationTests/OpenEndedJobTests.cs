using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-4 (R-5, BR-15). A fresh database and clock per test: each moves the month.</summary>
[Trait("Category", "Integration")]
public sealed class OpenEndedJobTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Opens_ThroughTwelveMonthsAhead()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var job = await owner.NewJobAsync("40000", api.OpenEnded());

        Assert.Equal(Enumerable.Range(0, 13).Select(i => (api.Month(i), "40000.00")), job.Plan());
        Assert.Equal(("40000.00", "2027-12"), (job.ContractAmount, job.PlannedThrough));
    }

    [Fact]
    public async Task MonthTurns_AddsOneLine()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());

        // 23:59:59 of the last day, organization time, is still December.
        api.MoveTo(new DateTime(2026, 12, 31, 23, 59, 59));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        Assert.Equal(13, (await owner.JobAsync(job.Id)).Lines.Count);

        api.MoveTo(new DateTime(2027, 1, 1, 0, 0, 0));
        var first = await owner.JobAsync(job.Id);
        var again = await owner.JobAsync(job.Id);

        Assert.Equal(job.Plan().Append(("2028-01", "40000.00")), first.Plan());
        Assert.Equivalent(first, again, strict: true);
    }

    [Fact]
    public async Task ParallelReads_AddNoDuplicate()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var jobs = new[] { await owner.NewJobAsync("40000", api.OpenEnded()), await owner.NewJobAsync("15000", api.OpenEnded()) };
        api.MoveTo(new DateTime(2027, 3, 1, 0, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var reads = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => owner.JobAsync(jobs[i % 2].Id)));

        // Three months entered the horizon; every reader already sees all of them, once.
        Assert.All(reads, r => Assert.Equal(Enumerable.Range(0, 16).Select(i => new Domain.Common.Period(2026, 12).AddMonths(i).ToString()), r.Lines.Select(l => l.Period)));
    }

    [Fact]
    public async Task RemovedLine_IsNotAddedBack()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());
        var kept = job.Lines.Where(l => l.Period != "2027-08").Select(l => ((Guid?)l.Id, l.Period, l.Amount)).ToArray();
        await (await owner.PutPlanAsync(job.Id, job.Version, kept)).ReadJobAsync();
        api.MoveTo(new DateTime(2027, 1, 1, 0, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var after = await owner.JobAsync(job.Id);

        Assert.Equal(13, after.Lines.Count);
        Assert.DoesNotContain(after.Lines, l => l.Period == "2027-08");
        Assert.Contains(after.Lines, l => l.Period == "2028-01");
    }

    [Fact]
    public async Task End_RemovesLaterWaiting_KeepsCollected()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());
        await api.MarkCollectedAsync(DevSeed.BoreasId, job.Lines.Single(l => l.Period == "2027-05").Id);

        var ended = await (await owner.EndJobAsync(job.Id, job.Version, "2027-02")).ReadJobAsync();

        Assert.Equal(["2026-12", "2027-01", "2027-02", "2027-05"], ended.Lines.Select(l => l.Period));
        Assert.Equal(("2027-02", "Collected"), (ended.EndMonth, ended.Lines[^1].Status));
        Assert.Equal("Active", ended.Status);
    }

    [Fact]
    public async Task End_BeyondHorizon_PlansToTheLastMonth()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());

        var early = await owner.EndJobAsync(job.Id, job.Version, "2026-11");
        var bad = await owner.EndJobAsync(job.Id, job.Version, "Mart");
        var ended = await (await owner.EndJobAsync(job.Id, job.Version, "2028-06")).ReadJobAsync();
        var again = await owner.EndJobAsync(job.Id, ended.Version, "2028-07");

        Assert.Equal(["lastMonth"], (await early.FieldErrorsAsync()).Keys);
        Assert.Equal(["lastMonth"], (await bad.FieldErrorsAsync()).Keys);
        Assert.Equal((19, "2028-06"), (ended.Lines.Count, ended.Lines[^1].Period));
        Assert.Equal("job_already_ended", await again.CodeAsync());
    }

    [Fact]
    public async Task EndedJob_IsNotExtended()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var ended = await owner.NewJobAsync("40000", api.OpenEnded());
        ended = await (await owner.EndJobAsync(ended.Id, ended.Version, "2027-12")).ReadJobAsync();
        var cancelled = await owner.NewJobAsync("40000", api.OpenEnded());
        cancelled = await (await owner.CancelJobAsync(cancelled.Id, cancelled.Version)).ReadJobAsync();
        api.MoveTo(new DateTime(2027, 4, 1, 0, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        Assert.Equivalent(ended, await owner.JobAsync(ended.Id), strict: true);
        Assert.Equivalent(cancelled, await owner.JobAsync(cancelled.Id), strict: true);
    }
}
