using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-9 (R-9, BR-10): every change of a job is logged with its values and its actor.</summary>
[Trait("Category", "Integration")]
public sealed class JobEventLogTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryChange_IsLogged_WithBeforeAfterActor()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var (ownerId, salesId) = (await owner.UserIdAsync(), await sales.UserIdAsync());
        var (m0, m1) = (api.Month(), api.Month(1));
        var sent = await sales.SentAsync(api, "40000");
        var start = api.Clock.GetUtcNow();

        var won = await (await sales.WinAsync(sent, api.OpenEnded())).ReadWonAsync();
        var job = await owner.JobAsync(won.Job!.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var edited = await (await owner.PutPlanAsync(job.Id, job.Version, (job.Lines[0].Id, m0, "55000.50"), (job.Lines[1].Id, m1, "40000"))).ReadJobAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var ended = await (await owner.EndJobAsync(job.Id, edited.Version, m0)).ReadJobAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var emptied = await (await owner.PutPlanAsync(job.Id, ended.Version)).ReadJobAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await (await owner.CompleteJobAsync(job.Id, emptied.Version)).ReadJobAsync();

        var whole = string.Join("; ", Enumerable.Range(0, 13).Select(i => $"{api.Month(i)} 40000.00"));
        Assert.Equal(
            [
                ("job.opened", null, $"{job.Number} OpenEnded 40000.00 from {m0} {sent.Number}", salesId, start),
                ("job.plan_edited", whole, $"{m0} 55000.50; {m1} 40000.00", ownerId, start.AddMinutes(1)),
                ("job.ended", $"{m0} 55000.50; {m1} 40000.00", $"until {m0}: {m0} 55000.50", ownerId, start.AddMinutes(2)),
                ("job.plan_edited", $"until {m0}: {m0} 55000.50", $"until {m0}: ", ownerId, start.AddMinutes(3)),
                ("job.completed", "Active", "Completed", ownerId, start.AddMinutes(4)),
            ],
            await EventsAsync(job.Id));
    }

    [Fact]
    public async Task Cancel_IsLogged_RefusedChangeIsNot()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000");

        await owner.CompleteJobAsync(job.Id, job.Version);
        await owner.PutPlanAsync(job.Id, job.Version, (null, api.Month(), "999.99"));
        api.Clock.Advance(TimeSpan.FromSeconds(1));
        await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();

        Assert.Equal([("job.opened", null), ("job.cancelled", "Active")], (await EventsAsync(job.Id)).Select(e => (e.Type, e.Before)));
    }

    [Fact]
    public async Task SixtyLinePlan_IsLoggedWhole()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("600000", api.Installments(60));

        api.Clock.Advance(TimeSpan.FromSeconds(1));
        await (await owner.PutPlanAsync(job.Id, job.Version, (null, api.Month(), "600000"))).ReadJobAsync();

        var edit = (await EventsAsync(job.Id))[^1];
        Assert.Equal(string.Join("; ", job.Lines.Select(l => $"{l.Period} {l.Amount}")), edit.Before);
        Assert.Equal($"{api.Month()} 600000.00", edit.After);
    }

    private async Task<List<(string Type, string? Before, string? After, Guid Actor, DateTimeOffset At)>> EventsAsync(Guid jobId)
    {
        await using var db = api.Db(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityId == jobId).OrderBy(e => e.OccurredAt).ToListAsync(Ct);
        Assert.All(events, e => Assert.Equal((DevSeed.BoreasId, "Job"), (e.TenantId, e.EntityType)));
        return [.. events.Select(e => (e.EventType, e.Before, e.After, e.ActorUserId, e.OccurredAt))];
    }
}
