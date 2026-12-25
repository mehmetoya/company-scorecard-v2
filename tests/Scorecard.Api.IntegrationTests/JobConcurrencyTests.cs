using System.Net;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-2, AC-9: of two changes at once, one is saved and the other is told.</summary>
[Trait("Category", "Integration")]
public sealed class JobConcurrencyTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const int Rounds = 5;

    [Fact]
    public async Task ParallelOpensForOneQuote_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await tabA.NewCustomerAsync("Yarış A.Ş.");

        for (var round = 0; round < Rounds; round++)
        {
            var quoteId = await api.WonQuoteWithoutJobAsync(DevSeed.BoreasId, customer.Id, 1_000m);

            var responses = await Task.WhenAll(tabA.PostJobFromQuoteAsync(quoteId), tabB.PostJobFromQuoteAsync(quoteId));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.Created);
            Assert.Equal((HttpStatusCode.Conflict, "job_exists"), (loser.StatusCode, await loser.CodeAsync()));
            await AssertOneJobAsync(quoteId);
        }
    }

    [Fact]
    public async Task ParallelWins_OpenOneJob()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasSales);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);

        for (var round = 0; round < Rounds; round++)
        {
            var sent = await tabA.SentAsync(api);

            var responses = await Task.WhenAll(tabA.WinAsync(sent, api.Installments(2)), tabB.WinAsync(sent));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (loser.StatusCode, await loser.CodeAsync()));
            await AssertOneJobAsync(sent.Id);
        }
    }

    [Fact]
    public async Task StaleVersion_IsRefused()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var stale = await owner.NewJobAsync("40000", api.OpenEnded());
        var current = await (await owner.PutPlanAsync(stale.Id, stale.Version, (null, api.Month(), "40000"))).ReadJobAsync();

        HttpResponseMessage[] responses =
        [
            await owner.PutPlanAsync(stale.Id, stale.Version, (null, api.Month(1), "40000")),
            await owner.EndJobAsync(stale.Id, stale.Version, api.Month(1)),
            await owner.CompleteJobAsync(stale.Id, stale.Version),
            await owner.CancelJobAsync(stale.Id, stale.Version),
        ];

        foreach (var response in responses)
        {
            Assert.Equal((HttpStatusCode.Conflict, "job_changed"), (response.StatusCode, await response.CodeAsync()));
            Assert.Contains("İş bu arada değişti; sayfayı yenileyip tekrar deneyin.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        Assert.Equivalent(current, await owner.JobAsync(stale.Id), strict: true);
    }

    [Fact]
    public async Task ParallelEdits_OneWins()
    {
        var tabA = await api.SignedInClientAsync(Seed.BoreasOwner);
        var tabB = await api.SignedInClientAsync(Seed.BoreasOwner);

        for (var round = 0; round < Rounds; round++)
        {
            var job = await tabA.NewJobAsync("100000", api.Installments(2));

            var responses = await Task.WhenAll(
                tabA.PutPlanAsync(job.Id, job.Version, (null, api.Month(3), "40000"), (null, api.Month(4), "60000")),
                tabB.PutPlanAsync(job.Id, job.Version, (job.Lines[0].Id, api.Month(5), "100000")));

            var winner = await Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK).ReadJobAsync();
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "job_changed"), (loser.StatusCode, await loser.CodeAsync()));

            // Never a mix of the two plans: the total still equals the contract (BR-12).
            Assert.Equal(winner.Plan(), (await tabA.JobAsync(job.Id)).Plan());
            Assert.Equal("100000.00", winner.PlanTotal);
        }
    }

    private async Task AssertOneJobAsync(Guid quoteId)
    {
        await using var db = api.Db(DevSeed.BoreasId);
        Assert.Equal(1, await db.Jobs.CountAsync(j => j.QuoteId == quoteId, TestContext.Current.CancellationToken));
    }
}
