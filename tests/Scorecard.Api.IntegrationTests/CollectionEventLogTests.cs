using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-8 (R-6, BR-10, BR-14): a collection and its undoing are logged.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionEventLogTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task CollectAndUndo_AreLogged_WithAmountDateActor()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var job = await owner.NewJobAsync("10000");
        var line = job.Lines[0].Id;
        var (month, on) = (api.Month(), api.Today().AddDays(-3));
        var start = api.Clock.GetUtcNow();

        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var collected = await (await finance.CollectAsync(job.Id, job.Version, line, on, "4000.50", "Gizli not")).ReadCollectedAsync();
        await finance.CollectAsync(job.Id, collected.Version, line, on, "1");
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await (await owner.UndoCollectionAsync(job.Id, collected.Version, line)).ReadCollectedAsync();

        await using var db = api.Db(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityId == job.Id && e.EventType != "job.opened").OrderBy(e => e.OccurredAt).ToListAsync(TestContext.Current.CancellationToken);
        var whole = $"{month} 10000.00 Waiting (line {line})";
        var split = $"{month} 4000.50 Collected {on:yyyy-MM-dd} (line {line}); rest {month} 5999.50 Waiting";
        var undone = $"{month} 4000.50 Waiting (line {line}); rest {month} 5999.50 Waiting";
        Assert.Equal(
            [
                ("job.line_collected", whole, split, await finance.UserIdAsync(), start.AddMinutes(1)),
                ("job.collection_undone", split, undone, await owner.UserIdAsync(), start.AddMinutes(2)),
            ],
            events.Select(e => (e.EventType, e.Before!, e.After!, e.ActorUserId, e.OccurredAt)));
        Assert.All(events, e => Assert.Equal((DevSeed.BoreasId, "Job"), (e.TenantId, e.EntityType)));
    }
}
