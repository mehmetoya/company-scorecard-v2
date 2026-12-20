using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 AC-9 (BR-10): transitions, revisions and hand-overs are logged; the log never changes.</summary>
[Trait("Category", "Integration")]
public sealed class EventLogTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private ScorecardDbContext Boreas() =>
        new(api.Services.CreateScope().ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), new FixedTenant(DevSeed.BoreasId));

    [Fact]
    public async Task Transitions_AreLogged_WithBeforeAfterActor()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var ownerId = await owner.UserIdAsync();
        var salesId = await sales.UserIdAsync();
        var ozanId = await (await api.SignedInClientAsync(Seed.BoreasSales2)).UserIdAsync();
        var start = api.Clock.GetUtcNow();

        var draft = await sales.DraftAsync(api, "450000");
        var edited = await (await sales.PutDraftAsync(draft, "460000", api.Today().AddDays(30))).ReadQuoteAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var sent = await (await sales.SendAsync(edited.Id, edited.Version)).ReadQuoteAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var revised = await (await sales.AddRevisionAsync(sent.Id, sent.Version, "420000", api.Today().AddDays(30))).ReadQuoteAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var assigned = await (await owner.AssignAsync(revised.Id, revised.Version, ozanId)).ReadQuoteAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await (await owner.CloseAsync(assigned.Id, assigned.Version, "Lost", "Price")).ReadQuoteAsync();

        await using var db = Boreas();
        var events = await db.EventLog.Where(e => e.EntityId == draft.Id).OrderBy(e => e.OccurredAt).ThenBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                ("quote.opened", null, "Draft R0", salesId, start),
                ("quote.sent", "Draft R0", "Sent R0", salesId, start.AddMinutes(1)),
                ("quote.revision_added", "Sent R0 460000.00", "InRevision R1 420000.00", salesId, start.AddMinutes(2)),
                ("quote.assigned", salesId.ToString(), ozanId.ToString(), ownerId, start.AddMinutes(3)),
                ("quote.closed", "InRevision R1", "Lost R1 Price", ownerId, start.AddMinutes(4)),
            ],
            events.Select(e => (e.EventType, e.Before, e.After, e.ActorUserId, e.OccurredAt)).ToList());
        Assert.All(events, e => Assert.Equal((DevSeed.BoreasId, "Quote"), (e.TenantId, e.EntityType)));
    }

    [Fact]
    public async Task EventLog_RejectsUpdateAndDelete()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var ct = TestContext.Current.CancellationToken;

        await using (var db = Boreas())
        {
            var update = await Assert.ThrowsAsync<PostgresException>(() =>
                db.EventLog.Where(e => e.EntityId == quote.Id).ExecuteUpdateAsync(u => u.SetProperty(e => e.After, "Won R0"), ct));
            var delete = await Assert.ThrowsAsync<PostgresException>(() =>
                db.EventLog.Where(e => e.EntityId == quote.Id).ExecuteDeleteAsync(ct));
            Assert.Contains("append-only", update.MessageText, StringComparison.Ordinal);
            Assert.Contains("append-only", delete.MessageText, StringComparison.Ordinal);
        }

        await using (var db = Boreas())
        {
            var entry = await db.EventLog.FirstAsync(e => e.EntityId == quote.Id, ct);
            db.EventLog.Remove(entry);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        }

        await using (var db = Boreas())
        {
            // Both entries survive unchanged. Opened and sent share one clock instant, so their
            // order is not asserted here (Transitions_AreLogged_WithBeforeAfterActor pins it).
            var events = await db.EventLog.Where(e => e.EntityId == quote.Id).Select(e => e.After).ToListAsync(ct);
            Assert.Equal(["Draft R0", "Sent R0"], events.Order(StringComparer.Ordinal));
        }
    }

    private sealed class FixedTenant(Guid tenantId) : ITenantContext
    {
        public bool IsAuthenticated => true;

        public Guid UserId => Guid.Empty;

        public Guid TenantId => tenantId;

        public Role Role => Role.Owner;
    }
}
