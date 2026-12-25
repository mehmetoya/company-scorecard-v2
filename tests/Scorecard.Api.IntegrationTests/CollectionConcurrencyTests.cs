using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-6: of two collections of one line, one is saved and its money counts once.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionConcurrencyTests : IAsyncLifetime
{
    private const int Rounds = 5;

    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task ParallelCollects_OneWins_ActualCountedOnce()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);

        for (var round = 1; round <= Rounds; round++)
        {
            var job = await owner.NewJobAsync("1000");
            var line = job.Lines[0].Id;

            var responses = await Task.WhenAll(
                owner.CollectAsync(job.Id, job.Version, line, api.Today(), "1000"),
                finance.CollectAsync(job.Id, job.Version, line, api.Today(), "1000"));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "job_changed"), (loser.StatusCode, await loser.CodeAsync()));
            Assert.Equal($"{round * 1000}.00", (await owner.ScorecardAsync()).QuarterActual);
        }
    }

    [Fact]
    public async Task StaleVersion_IsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var stale = await owner.NewJobAsync("1000", api.Installments(2));
        var current = await owner.CollectedAsync(api, stale);

        var collect = await owner.CollectAsync(stale.Id, stale.Version, stale.Lines[1].Id, api.Today(), "500");
        var undo = await owner.UndoCollectionAsync(stale.Id, stale.Version, stale.Lines[0].Id);

        foreach (var response in new[] { collect, undo })
        {
            Assert.Equal((HttpStatusCode.Conflict, "job_changed"), (response.StatusCode, await response.CodeAsync()));
        }

        Assert.Equivalent(current, await owner.CollectedJobAsync(stale.Id), strict: true);
    }

    [Fact]
    public async Task CollectedLine_IsNotCollectedAgain()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000");
        var collected = await owner.CollectedAsync(api, job);

        var again = await owner.CollectAsync(job.Id, collected.Version, job.Lines[0].Id, api.Today(), "1000");

        Assert.Equal((HttpStatusCode.Conflict, "line_collected"), (again.StatusCode, await again.CodeAsync()));
        Assert.Equal("1000.00", (await owner.ScorecardAsync()).QuarterActual);
    }
}
