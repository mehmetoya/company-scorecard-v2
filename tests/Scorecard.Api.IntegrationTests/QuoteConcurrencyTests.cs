using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 R-11 (AC-3, AC-4): two tabs changing one quote at once — one wins, nothing half-written.</summary>
[Trait("Category", "Integration")]
public sealed class QuoteConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const int Rounds = 5;

    [Fact]
    public async Task ParallelRevisions_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasSales);
        var tabB = await api.SignedInClientAsync(Seed.BoreasSales);

        for (var round = 0; round < Rounds; round++)
        {
            var sent = await tabA.SentAsync(api, "450000");

            var responses = await Task.WhenAll(
                tabA.AddRevisionAsync(sent.Id, sent.Version, "420000", api.Today().AddDays(30), "A"),
                tabB.AddRevisionAsync(sent.Id, sent.Version, "410000", api.Today().AddDays(30), "B"));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (loser.StatusCode, await loser.CodeAsync()));
            var after = await tabA.QuoteAsync(sent.Id);
            Assert.Equal([0, 1], after.Revisions.Select(r => r.Number));
            Assert.Equal("InRevision", after.Status);
        }
    }

    [Fact]
    public async Task ParallelClose_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasSales);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);

        for (var round = 0; round < Rounds; round++)
        {
            var sent = await tabA.SentAsync(api);

            var responses = await Task.WhenAll(
                tabA.CloseAsync(sent.Id, sent.Version, "Won"),
                tabB.CloseAsync(sent.Id, sent.Version, "Lost", "Price"));

            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (loser.StatusCode, await loser.CodeAsync()));
            var closed = await winner.ReadQuoteAsync();
            var after = await tabA.QuoteAsync(sent.Id);
            Assert.Equal((closed.Status, closed.LossReason, closed.WonAmount), (after.Status, after.LossReason, after.WonAmount));
        }
    }
}
