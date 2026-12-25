using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Jobs;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0005 AC-2, AC-3 (R-2…R-4): a job from a won quote, from an older won quote, or directly.</summary>
[Trait("Category", "Integration")]
public sealed class JobOpeningTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Won_OpensJob_WithLastRevisionAmount_InCurrentMonth()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api, "760000");
        var revised = await (await sales.AddRevisionAsync(sent.Id, sent.Version, "720000", api.Today().AddDays(30))).ReadQuoteAsync();

        // The shipped request body, without a plan, keeps working.
        var won = await (await sales.CloseAsync(revised.Id, revised.Version, "Won")).ReadWonAsync();
        var job = await sales.JobAsync(won.Job!.Id);

        Assert.Equal(("Won", won.Job.Number), (won.Status, job.Number));
        Assert.Equal((sent.CustomerId, sent.Title, sent.Id, sent.Number), (job.CustomerId, job.Title, job.QuoteId, job.QuoteNumber));
        Assert.Equal(("720000.00", "OneTime", "Active", "720000.00"), (job.ContractAmount, job.Allocation, job.Status, job.PlanTotal));
        Assert.Equal([(api.Month(), "720000.00")], job.Plan());
        Assert.All(job.Lines, l => Assert.Equal("Waiting", l.Status));
    }

    [Fact]
    public async Task Won_WithPlan_UsesIt()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api, "720000");

        var won = await (await sales.WinAsync(sent, api.Installments(3))).ReadWonAsync();
        var job = await sales.JobAsync(won.Job!.Id);

        Assert.Equal(("Installments", 3), (job.Allocation, job.InstallmentCount));
        Assert.Equal([(api.Month(), "240000.00"), (api.Month(1), "240000.00"), (api.Month(2), "240000.00")], job.Plan());
    }

    [Fact]
    public async Task Won_InvalidPlan_LeavesQuoteOpen()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api);

        var tooMany = await sales.WinAsync(sent, api.Installments(61));
        var tooLate = await sales.WinAsync(sent, api.OpenEnded(13));

        Assert.Equal(["installments"], (await tooMany.FieldErrorsAsync()).Keys);
        Assert.Equal(["firstMonth"], (await tooLate.FieldErrorsAsync()).Keys);
        var after = await sales.QuoteAsync(sent.Id);
        Assert.Equal(("Sent", sent.Version), (after.Status, after.Version));
    }

    [Fact]
    public async Task LostOrAbandoned_OpensNoJob()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api);

        await (await sales.CloseAsync(sent.Id, sent.Version, "Lost", "Price")).ReadQuoteAsync();

        await using var db = api.Db(DevSeed.BoreasId);
        Assert.False(await db.Jobs.AnyAsync(j => j.QuoteId == sent.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task JobInsertFails_QuoteStaysOpen()
    {
        await using var broken = new SameNumberApi();
        await broken.InitializeAsync();
        var owner = await broken.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("1000");
        var sent = await owner.SentAsync(broken);

        // The database refuses the job's number; quote, job and event are one transaction.
        var response = await owner.WinAsync(sent);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var after = await owner.QuoteAsync(sent.Id);
        Assert.Equal(("Sent", sent.Version, null), (after.Status, after.Version, after.WonAmount));
        await using var db = broken.Db(DevSeed.BoreasId);
        var ct = TestContext.Current.CancellationToken;
        Assert.False(await db.Jobs.AnyAsync(j => j.QuoteId == sent.Id, ct));
        Assert.False(await db.EventLog.AnyAsync(e => e.EntityId == sent.Id && e.EventType == "quote.closed", ct));
    }

    /// <summary>
    /// VERIFY round 1, L-1: with the real counter. The organization's first job creates the counter's
    /// row; on the request's own context that save would also close the quote, before its job exists.
    /// </summary>
    [Fact]
    public async Task FirstJobOfOrganization_LineInsertFails_QuoteStaysOpen()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fresh = new ApiFactory();
        await fresh.InitializeAsync();
        await using var db = fresh.Db(DevSeed.BoreasId);
        Assert.False(await db.JobSequences.AnyAsync(ct));
        await db.Database.ExecuteSqlAsync($"ALTER TABLE revenue_lines ADD CONSTRAINT refuse_every_line CHECK (false) NOT VALID", ct);
        var owner = await fresh.SignedInClientAsync(Seed.BoreasOwner);
        var sent = await owner.SentAsync(fresh);

        var response = await owner.WinAsync(sent);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(1, (await db.JobSequences.SingleAsync(ct)).Last);
        var after = await owner.QuoteAsync(sent.Id);
        Assert.Equal(("Sent", sent.Version, null), (after.Status, after.Version, after.WonAmount));
        Assert.False(await db.Jobs.AnyAsync(ct));
        Assert.False(await db.EventLog.AnyAsync(e => e.EntityId == sent.Id && e.EventType == "quote.closed", ct));
    }

    [Fact]
    public async Task SecondJobForQuote_Rejected()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sent = await owner.SentAsync(api);

        var notWon = await owner.PostJobFromQuoteAsync(sent.Id);
        await (await owner.WinAsync(sent)).ReadWonAsync();
        var second = await owner.PostJobFromQuoteAsync(sent.Id);

        Assert.Equal((HttpStatusCode.Conflict, "quote_not_won"), (notWon.StatusCode, await notWon.CodeAsync()));
        Assert.Equal((HttpStatusCode.Conflict, "job_exists"), (second.StatusCode, await second.CodeAsync()));
    }

    [Fact]
    public async Task OlderWonQuote_IsOffered_AndOpensOnce()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await owner.NewCustomerAsync("Eski Müşteri");
        var quoteId = await api.WonQuoteWithoutJobAsync(DevSeed.BoreasId, customer.Id, 90_000m);

        var offered = Assert.Single(await owner.OpenableQuotesAsync(), q => q.Id == quoteId);
        var job = await (await owner.PostJobFromQuoteAsync(quoteId, api.Installments(2))).ReadJobAsync();

        Assert.Equal(("Eski kazanım", "Eski Müşteri", "90000.00"), (offered.Title, offered.CustomerTitle, offered.Amount));
        Assert.Equal((quoteId, customer.Id, "90000.00", 2), (job.QuoteId, job.CustomerId, job.ContractAmount, job.Lines.Count));
        Assert.DoesNotContain(await owner.OpenableQuotesAsync(), q => q.Id == quoteId);
    }

    [Fact]
    public async Task Create_DirectJob_WithKurus()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var job = await owner.NewJobAsync("100000.50", new PlanDto("Monthly", api.Month(), LastMonth: api.Month(2)));

        Assert.Equal((null, "Monthly", null), (job.QuoteId, job.Allocation, job.InstallmentCount));
        Assert.Equal([(api.Month(), "33333.50"), (api.Month(1), "33333.50"), (api.Month(2), "33333.50")], job.Plan());
    }

    [Theory]
    [InlineData("Installments", 1, null, "installments")]
    [InlineData("Installments", 61, null, "installments")]
    [InlineData("Installments", null, null, "installments")]
    [InlineData("Monthly", null, "2026-11", "lastMonth")]
    [InlineData("Monthly", null, null, "lastMonth")]
    [InlineData("Monthly", null, "2031-12", "lastMonth")]
    public async Task Create_RejectsInvalidPlan(string kind, int? installments, string? lastMonth, string field)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await owner.NewCustomerAsync("Plan " + Guid.NewGuid().ToString("N")[..8]);

        var response = await owner.PostJobAsync(customer.Id, "Plan", "100000", new PlanDto(kind, "2026-12", installments, lastMonth));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([field], (await response.FieldErrorsAsync()).Keys);
    }

    [Fact]
    public async Task Create_AcceptsTwoAndSixtyInstallments()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        Assert.Equal(2, (await owner.NewJobAsync("100000", api.Installments(2))).Lines.Count);
        Assert.Equal(60, (await owner.NewJobAsync("100000", api.Installments(60))).Lines.Count);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10.001")]
    [InlineData("abc")]
    [InlineData(null)]
    [InlineData("1000000000000")]
    public async Task Create_RejectsInvalidFields_AllAtOnce(string? amount)
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var response = await owner.PostJobAsync(null, " ", amount, new PlanDto("Installments", "2026-12", 1));

        Assert.Equal(["amount", "customerId", "installments", "title"], (await response.FieldErrorsAsync()).Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task List_FiltersByStatus_AndSearchesInTurkish()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var customer = await owner.NewCustomerAsync("IŞIKLI Yapı");
        var job = await (await owner.PostJobAsync(customer.Id, "Çatı İzolasyonu", "1000")).ReadJobAsync();
        var before = (await owner.JobsAsync()).Summary.ActiveCount;

        Assert.Contains((await owner.JobsAsync("?q=%C3%A7at%C4%B1%20izo")).Items, j => j.Id == job.Id);
        Assert.Contains((await owner.JobsAsync("?q=%C4%B1%C5%9F%C4%B1k")).Items, j => j.Id == job.Id);
        Assert.Contains((await owner.JobsAsync("?q=" + Uri.EscapeDataString(job.Number))).Items, j => j.Id == job.Id);
        Assert.Empty((await owner.JobsAsync("?q=%25")).Items);
        Assert.Equal("Active", Assert.Single((await owner.JobsAsync("?status=active")).Items, j => j.Id == job.Id).Status);

        await (await owner.CancelJobAsync(job.Id, job.Version)).ReadJobAsync();

        Assert.DoesNotContain((await owner.JobsAsync("?status=active")).Items, j => j.Id == job.Id);
        Assert.Contains((await owner.JobsAsync("?status=cancelled")).Items, j => j.Id == job.Id);
        Assert.Equal(before - 1, (await owner.JobsAsync()).Summary.ActiveCount);
    }

    /// <summary>An API whose job counter is broken: every job gets number 1.</summary>
    private sealed class SameNumberApi : ApiFactory
    {
        protected override void ConfigureTestServices(IServiceCollection services)
        {
            services.RemoveAll<IJobNumbers>();
            services.AddSingleton<IJobNumbers, AlwaysOne>();
        }

        private sealed class AlwaysOne : IJobNumbers
        {
            public Task<int> NextAsync(CancellationToken cancellationToken) => Task.FromResult(1);
        }
    }
}
