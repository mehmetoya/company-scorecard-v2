using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0006 AC-7: who collects, who only reads, and another organization's line.</summary>
[Trait("Category", "Integration")]
public sealed class CollectionAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Seed.BoreasOwner)]
    [InlineData(Seed.BoreasFinance)]
    public async Task OwnerAndFinance_CollectAndUndo(string email)
    {
        var job = await (await api.SignedInClientAsync(Seed.BoreasOwner)).NewJobAsync("1000");
        var client = await api.SignedInClientAsync(email);

        var collected = await client.CollectedAsync(api, job);
        var undone = await (await client.UndoCollectionAsync(job.Id, collected.Version, job.Lines[0].Id)).ReadCollectedAsync();

        Assert.Equal(("Collected", "Waiting"), (collected.Lines[0].Status, undone.Lines[0].Status));
    }

    [Fact]
    public async Task Sales_ReadsOnly()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("1000", api.Installments(2));
        var collected = await owner.CollectedAsync(api, job);
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);

        Assert.Contains((await sales.CollectionsAsync("collected")).Items, i => i.LineId == job.Lines[0].Id);
        Assert.Contains((await sales.CollectionsAsync("upcoming")).Items, i => i.LineId == job.Lines[1].Id);
        await AssertWritesAsync(sales, collected, HttpStatusCode.Forbidden);
        Assert.Equivalent(collected, await owner.CollectedJobAsync(job.Id), strict: true);
    }

    [Fact]
    public async Task Viewer_Forbidden()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var collected = await owner.CollectedAsync(api, await owner.NewJobAsync("1000", api.Installments(2)));
        var viewer = await api.SignedInClientAsync(Seed.BoreasViewer);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/collections", Ct)).StatusCode);
        await AssertWritesAsync(viewer, collected, HttpStatusCode.Forbidden);
        Assert.Equivalent(collected, await owner.CollectedJobAsync(collected.Id), strict: true);
    }

    [Fact]
    public async Task NeighborLine_IsNotFound_AndUnchanged()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var own = await boreas.NewJobAsync("1000");
        var neighbor = await kuzey.CollectedAsync(api, await kuzey.NewJobAsync("1000", api.Installments(2)));

        // The neighbor's job, and the neighbor's lines through one's own job.
        await AssertWritesAsync(boreas, neighbor, HttpStatusCode.NotFound);
        await AssertWritesAsync(boreas, neighbor with { Id = own.Id, Version = own.Version }, HttpStatusCode.NotFound);

        Assert.Equivalent(neighbor, await kuzey.CollectedJobAsync(neighbor.Id), strict: true);
        Assert.Equivalent(own, await boreas.JobAsync(own.Id), strict: true);
        foreach (var view in new[] { "overdue", "thisMonth", "upcoming", "collected" })
        {
            Assert.DoesNotContain((await boreas.CollectionsAsync(view)).Items, i => i.JobId == neighbor.Id);
        }

        Assert.Contains((await kuzey.CollectionsAsync("collected")).Items, i => i.JobId == neighbor.Id);
    }

    [Fact]
    public async Task NeighborMoney_IsNotOnTheScorecard()
    {
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        await kuzey.CollectedAsync(api, await kuzey.NewJobAsync("987654.32"));

        var card = await (await api.SignedInClientAsync(Seed.BoreasOwner)).ScorecardAsync();

        Assert.NotEqual("0.00", (await kuzey.ScorecardAsync()).QuarterActual);
        Assert.True(decimal.Parse(card.QuarterActual, System.Globalization.CultureInfo.InvariantCulture) < 987_654.32m);
    }

    private async Task AssertWritesAsync(HttpClient client, CollectedJobDto job, HttpStatusCode expected)
    {
        var collect = await client.CollectAsync(job.Id, job.Version, job.Lines.First(l => l.Status == "Waiting").Id, api.Today(), "1");
        var undo = await client.UndoCollectionAsync(job.Id, job.Version, job.Lines.First(l => l.Status == "Collected").Id);
        Assert.Equal((expected, expected), (collect.StatusCode, undo.StatusCode));
    }
}
