using System.Net;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-7, AC-8 (R-8): the RBAC row for jobs, and another organization's records.</summary>
[Trait("Category", "Integration")]
public sealed class JobAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_CreatesAndEdits()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var job = await owner.NewJobAsync("1000");
        var edited = await (await owner.PutPlanAsync(job.Id, job.Version, (null, api.Month(2), "1000"))).ReadJobAsync();
        var cancelled = await (await owner.CancelJobAsync(job.Id, edited.Version)).ReadJobAsync();

        Assert.Equal([(api.Month(2), "1000.00")], edited.Plan());
        Assert.Equal("Cancelled", cancelled.Status);
    }

    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasFinance)]
    public async Task SalesAndFinance_ReadAll_WritesForbidden(string email)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var job = await owner.NewJobAsync("40000", api.OpenEnded());
        var reader = await api.SignedInClientAsync(email);

        Assert.Contains((await reader.JobsAsync()).Items, j => j.Id == job.Id);
        Assert.Equivalent(job, await reader.JobAsync(job.Id), strict: true);
        foreach (var response in await WritesAsync(reader, job))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        Assert.Equivalent(job, await owner.JobAsync(job.Id), strict: true);
    }

    [Fact]
    public async Task Viewer_Forbidden()
    {
        var job = await (await api.SignedInClientAsync(Seed.BoreasOwner)).NewJobAsync("1000");
        var viewer = await api.SignedInClientAsync(Seed.BoreasViewer);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/jobs", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync($"/api/jobs/{job.Id}", Ct)).StatusCode);
        Assert.All(await WritesAsync(viewer, job), r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task Sales_WinningQuote_OpensJob()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var colleague = await api.SignedInClientAsync(Seed.BoreasSales2);

        var won = await (await sales.WinAsync(await sales.SentAsync(api))).ReadWonAsync();

        // Sales reads every job, also one from a colleague's quote.
        Assert.Equal(won.Job!.Number, (await colleague.JobAsync(won.Job.Id)).Number);
    }

    [Fact]
    public async Task NeighborCustomerOrQuote_IsNotFound_NothingWritten()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var customer = await kuzey.NewCustomerAsync("Komşu " + Guid.NewGuid().ToString("N")[..8]);
        var quoteId = await api.WonQuoteWithoutJobAsync(DevSeed.KuzeyId, customer.Id, 5_000m);
        Assert.Contains(await kuzey.OpenableQuotesAsync(), q => q.Id == quoteId);
        int before;
        await using (var db = api.Db(DevSeed.BoreasId))
        {
            before = await db.Jobs.CountAsync(Ct);
        }

        var byCustomer = await boreas.PostJobAsync(customer.Id, "Komşunun işi", "1000");
        var byQuote = await boreas.PostJobFromQuoteAsync(quoteId);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (byCustomer.StatusCode, byQuote.StatusCode));
        Assert.DoesNotContain(await boreas.OpenableQuotesAsync(), q => q.Id == quoteId);
        Assert.Contains(await kuzey.OpenableQuotesAsync(), q => q.Id == quoteId);
        await using (var db = api.Db(DevSeed.BoreasId))
        {
            Assert.Equal(before, await db.Jobs.CountAsync(Ct));
        }
    }

    [Fact]
    public async Task NeighborLineId_IsNotFound()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var own = await boreas.NewJobAsync("1000");
        var neighbor = await kuzey.NewJobAsync("1000");

        var response = await boreas.PutPlanAsync(own.Id, own.Version, (neighbor.Lines[0].Id, api.Month(4), "1000"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equivalent(neighbor, await kuzey.JobAsync(neighbor.Id), strict: true);
        Assert.Equivalent(own, await boreas.JobAsync(own.Id), strict: true);
    }

    private async Task<HttpResponseMessage[]> WritesAsync(HttpClient client, JobDto job) =>
    [
        await client.GetAsync("/api/jobs/openable-quotes", Ct),
        await client.PostJobAsync(job.CustomerId, "Yetkisiz", "1000"),
        await client.PutPlanAsync(job.Id, job.Version, (null, api.Month(), "1000")),
        await client.EndJobAsync(job.Id, job.Version, api.Month(1)),
        await client.CompleteJobAsync(job.Id, job.Version),
        await client.CancelJobAsync(job.Id, job.Version),
    ];
}
