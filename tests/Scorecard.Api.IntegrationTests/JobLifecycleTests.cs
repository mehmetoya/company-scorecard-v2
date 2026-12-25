using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-6 (R-1, R-7, BR-4): completing, cancelling, and a closed job that stays closed.</summary>
[Trait("Category", "Integration")]
public sealed class JobLifecycleTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Complete_WithWaitingLine_Rejected()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(2));
        await api.MarkCollectedAsync(DevSeed.BoreasId, job.Lines[0].Id);
        var running = await owner.NewJobAsync("40000", api.OpenEnded());

        var response = await owner.CompleteJobAsync(job.Id, job.Version);
        var notEnded = await owner.CompleteJobAsync(running.Id, running.Version);

        Assert.Equal((HttpStatusCode.Conflict, "job_has_waiting_lines"), (response.StatusCode, await response.CodeAsync()));
        Assert.Equal((HttpStatusCode.Conflict, "job_not_ended"), (notEnded.StatusCode, await notEnded.CodeAsync()));
        Assert.Equal("Active", (await owner.JobAsync(job.Id)).Status);
    }

    [Fact]
    public async Task Complete_AllCollected_Works()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(2));
        await api.MarkCollectedAsync(DevSeed.BoreasId, job.Lines[0].Id);
        await api.MarkCollectedAsync(DevSeed.BoreasId, job.Lines[1].Id);

        var completed = await (await owner.CompleteJobAsync(job.Id, job.Version)).ReadJobAsync();

        Assert.Equal(("Completed", "100000.00"), (completed.Status, completed.PlanTotal));
    }

    [Fact]
    public async Task Cancelled_ShowsLines_CountsNone()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("100000", api.Installments(3));
        await api.MarkCollectedAsync(DevSeed.BoreasId, job.Lines[0].Id);
        var active = (await owner.JobsAsync()).Summary.ActiveCount;

        var cancelled = await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();

        // The collected line happened and still counts; the two waiting ones are shown, not summed.
        Assert.Equal(("Cancelled", 3, "33333.33"), (cancelled.Status, cancelled.Lines.Count, cancelled.PlanTotal));
        Assert.Equal(active - 1, (await owner.JobsAsync()).Summary.ActiveCount);
    }

    [Fact]
    public async Task ClosedJob_RefusesEveryChange()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());
        var closed = await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();

        HttpResponseMessage[] responses =
        [
            await owner.PutPlanAsync(closed.Id, closed.Version, (null, api.Month(), "40000")),
            await owner.EndJobAsync(closed.Id, closed.Version, api.Month(1)),
            await owner.CompleteJobAsync(closed.Id, closed.Version),
            await owner.CancelJobAsync(closed.Id, closed.Version),
        ];

        foreach (var response in responses)
        {
            Assert.Equal((HttpStatusCode.Conflict, "job_closed"), (response.StatusCode, await response.CodeAsync()));
        }

        Assert.Equivalent(closed, await owner.JobAsync(job.Id), strict: true);
    }
}
