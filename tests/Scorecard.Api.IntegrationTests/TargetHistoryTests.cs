using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0007 AC-4 (BR-7, BR-10): every real change, and only that, is in the history for good.</summary>
[Trait("Category", "Integration")]
public sealed class TargetHistoryTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task ChangedMonth_ShowsWhoWhenOldNew_NewestFirst()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var first = api.Clock.GetUtcNow();
        var saved = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((3, "100"), (4, "50")), TargetCalls.Quarters((1, "90")))).ReadTargetsAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        var changed = await (await owner.SaveTargetsAsync(saved.Version, TargetCalls.Months((3, "120"), (4, "50")), TargetCalls.Quarters((1, "90")))).ReadTargetsAsync();

        TargetHistoryDto[] expected =
        [
            new(first.AddMinutes(5), "Selim Boreas", "2026-03", null, "100.00", "120.00"),
            new(first, "Selim Boreas", "2026-04", null, null, "50.00"),
            new(first, "Selim Boreas", null, 1, null, "90.00"),
            new(first, "Selim Boreas", "2026-03", null, null, "100.00"),
        ];
        Assert.Equal(expected, changed.History);
        Assert.Equal(expected, (await owner.TargetsAsync()).History);
    }

    [Fact]
    public async Task UnchangedValues_WriteNoHistory()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var nothing = await (await owner.SaveTargetsAsync(null, TargetCalls.Months())).ReadTargetsAsync();
        Assert.Null(nothing.Version);
        var saved = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((3, "100")))).ReadTargetsAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var again = await (await owner.SaveTargetsAsync(saved.Version, TargetCalls.Months((3, "100.00")))).ReadTargetsAsync();

        Assert.Equal(saved.Version, again.Version);
        Assert.Single(again.History);
    }

    [Fact]
    public async Task ClearedMonth_IsRecordedAsNoTarget()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var saved = await (await owner.SaveTargetsAsync(null, TargetCalls.Months((3, "100"), (4, "5")))).ReadTargetsAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var cleared = await (await owner.SaveTargetsAsync(saved.Version, TargetCalls.Months((3, " "), (4, "0")))).ReadTargetsAsync();

        Assert.Equal([("2026-04", "5.00", "0.00"), ("2026-03", "100.00", null)], cleared.History.Take(2).Select(h => (h.Period, h.Before, h.After)));
        Assert.Equal([null, "0.00"], cleared.Months.Skip(2).Take(2).Select(m => m.Amount));
    }

    [Fact]
    public async Task History_CannotBeChanged()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await (await owner.SaveTargetsAsync(null, TargetCalls.Months((3, "100")))).ReadTargetsAsync();
        var ct = TestContext.Current.CancellationToken;

        using var scope = api.Services.CreateScope();
        await using var db = new ScorecardDbContext(scope.ServiceProvider.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), new OwnerOf(DevSeed.BoreasId));
        var changes = db.EventLog.Where(e => e.EventType == "target.changed");
        Assert.Equal(1, await changes.CountAsync(ct));
        await Assert.ThrowsAsync<PostgresException>(() => changes.ExecuteUpdateAsync(u => u.SetProperty(e => e.After, "1.00"), ct));
        await Assert.ThrowsAsync<PostgresException>(() => changes.ExecuteDeleteAsync(ct));

        Assert.Equal("100.00", Assert.Single((await owner.TargetsAsync()).History).After);
    }
}
