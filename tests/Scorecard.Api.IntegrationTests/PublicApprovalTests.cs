using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Persistence;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0009 AC-4, AC-5, AC-6 (R-3…R-5, R-7): an approval wins the quote and opens one job, once.</summary>
[Trait("Category", "Integration")]
public sealed class PublicApprovalTests(PublicApi api) : IClassFixture<PublicApi>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Approve_WinsQuote_OpensOneJob_WithDefaultPlan()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, "480000");
        var link = await sales.NewLinkAsync(quote.Id);
        var at = api.Clock.GetUtcNow();

        var approved = await (await api.ApproveAsync(link.Key, 0, "  Deniz Örnek ")).ReadPublicAsync();

        Assert.Equal(("Approved", 0, "480000.00", new PublicApprovalDto("Deniz Örnek", at)), (approved.State, approved.Revision, approved.Amount, approved.Approval));
        Assert.Equal(approved, await (await api.OpenAsync(link.Key)).ReadPublicAsync());
        var won = await sales.LinkedQuoteAsync(quote.Id);
        Assert.Equal("Won", won.Status);
        var job = await sales.JobAsync(won.Job!.Id);
        Assert.Equal((quote.CustomerId, quote.Title, quote.Id, "480000.00", "OneTime"), (job.CustomerId, job.Title, job.QuoteId, job.ContractAmount, job.Allocation));
        Assert.Equal([(api.Month(), "480000.00")], job.Plan());
    }

    /// <summary>A job the customer opened is a job like any other: collected (0006), on the scorecard and in the projection (0008).</summary>
    [Fact]
    public async Task ApprovedJob_IsCollected_OnTheScorecard_AndInTheProjection()
    {
        await using var fresh = new PublicApi();
        await fresh.InitializeAsync();
        var owner = await fresh.SignedInClientAsync(Seed.BoreasOwner);
        var quote = await owner.SentAsync(fresh, "480000");
        await (await fresh.ApproveAsync((await owner.NewLinkAsync(quote.Id)).Key)).ReadPublicAsync();

        // The default plan is one line this month: it can be collected, and the projection starts next month.
        var waiting = Assert.Single((await owner.CollectionsAsync("thisMonth")).Items);
        Assert.Equal((quote.Title, "2026-12", "480000.00"), (waiting.JobTitle, waiting.Period, waiting.Amount));
        Assert.Equal("0.00", (await owner.ProjectionAsync()).TotalIncome);

        var job = await owner.JobAsync(waiting.JobId);
        job = await (await owner.PutPlanAsync(job.Id, job.Version, (job.Lines[0].Id, "2026-12", "180000"), (null, "2027-02", "300000"))).ReadJobAsync();
        var collected = await owner.CollectedAsync(fresh, job);
        Assert.Equal(["Collected", "Waiting"], collected.Lines.Select(l => l.Status));

        var card = await owner.ScorecardAsync();
        Assert.Equal(("180000.00", "180000.00", 0), (card.QuarterActual, card.MonthIncome, card.OverdueCount));
        var projection = await owner.ProjectionAsync();
        Assert.Equal(["0.00", "300000.00", "0.00"], projection.Months.Take(3).Select(m => m.Income));
        Assert.Equal("300000.00", projection.TotalIncome);

        // Nobody collects February: from 1 March it is overdue everywhere, and expected nowhere.
        fresh.MoveTo(new DateTime(2027, 3, 1, 9, 0, 0));
        owner = await fresh.SignedInClientAsync(Seed.BoreasOwner);
        (card, projection) = (await owner.ScorecardAsync(), await owner.ProjectionAsync());
        var overdue = await owner.CollectionsAsync("overdue");
        Assert.Equal([("300000.00", 1), ("300000.00", 1), ("300000.00", 1)], [(card.Overdue, card.OverdueCount), (projection.Overdue, projection.OverdueCount), (overdue.Total, overdue.Count)]);
        Assert.Equal((quote.Title, "2027-02"), (Assert.Single(card.OverdueItems).JobTitle, Assert.Single(overdue.Items).Period));
        Assert.Equal("0.00", projection.TotalIncome);
    }

    [Fact]
    public async Task Name_IsRequired_AtMost200()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);

        foreach (var name in new[] { null, "", "   ", new string('a', 201), "Deniz\0Örnek", "Deniz\nÖrnek", "Deniz\u001b[2JÖrnek", "Deniz\u0085Örnek", "Deniz\uFFFEÖrnek" })
        {
            var refused = await api.ApproveAsync(link.Key, 0, name);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal(["name"], (await refused.FieldErrorsAsync()).Keys);
        }

        Assert.Equal(["revision"], (await (await api.ApproveAsync(link.Key, null)).FieldErrorsAsync()).Keys);
        Assert.Equal("Sent", (await sales.QuoteAsync(quote.Id)).Status);
        Assert.Equal(200, (await (await api.ApproveAsync(link.Key, 0, new string('a', 200))).ReadPublicAsync()).Approval!.Name.Length);
    }

    /// <summary>The record is permanent: it must show who approved, and show it in the order it was typed.</summary>
    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u200B \u2060\uFEFF")]
    [InlineData("\u3164")]
    [InlineData("\uFFA0\u115F\u1160")]
    [InlineData("12345")]
    [InlineData("-.'")]
    [InlineData("\u0301")]
    [InlineData("Deniz\u202EkenrÖ")]
    [InlineData("Deniz\u202A\u202C Örnek")]
    [InlineData("\u2066Deniz\u2069 Örnek")]
    [InlineData("Deniz\u200E Örnek")]
    [InlineData("Deniz\u200F Örnek")]
    [InlineData("Deniz\u061C Örnek")]
    public async Task NameThatShowsNobody_OrTurnsTheText_IsRefused(string name)
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);

        var refused = await api.ApproveAsync((await sales.NewLinkAsync(quote.Id)).Key, 0, name);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(["name"], (await refused.FieldErrorsAsync()).Keys);
        Assert.Equal((0, 0), await CountsAsync(quote.Id));
    }

    [Theory]
    [InlineData("Seán O'Brien")]
    [InlineData("D’Angelo Ş. Öztürk-Işık")]
    [InlineData("M. A. Çağrı Jr.")]
    [InlineData("Zoe\u0308 I\u0307pek")]
    [InlineData("李小龍")]
    [InlineData("محمد علی\u200Cپور")]
    [InlineData("\U00020BB7野 家")]
    public async Task RealName_IsRecordedAsTyped(string name)
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);

        var approved = await (await api.ApproveAsync((await sales.NewLinkAsync(quote.Id)).Key, 0, name)).ReadPublicAsync();

        Assert.Equal(name, approved.Approval!.Name);
    }

    [Fact]
    public async Task SecondApproval_IsRefused_OneJob()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);
        await (await api.ApproveAsync(link.Key)).ReadPublicAsync();

        var second = await api.ApproveAsync(link.Key, 0, "Başka Biri");

        Assert.Equal((HttpStatusCode.Conflict, "approval_closed"), (second.StatusCode, await second.CodeAsync()));
        Assert.Equal("Deniz Örnek", (await (await api.OpenAsync(link.Key)).ReadPublicAsync()).Approval!.Name);
        Assert.Equal((1, 1), await CountsAsync(quote.Id));
    }

    [Fact]
    public async Task ParallelApprovals_OneWins_OneJob()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => api.ApproveAsync(link.Key, 0, $"Kişi {i}")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal((1, 1), await CountsAsync(quote.Id));
    }

    [Fact]
    public async Task JobCannotBeSaved_NothingIsWritten()
    {
        await using var broken = new SameNumberApi();
        await broken.InitializeAsync();
        var owner = await broken.SignedInClientAsync(Seed.BoreasOwner);
        await owner.NewJobAsync("1000");
        var quote = await owner.SentAsync(broken);
        var link = await owner.NewLinkAsync(quote.Id);

        // The database refuses the job's number; quote, approval, job and events are one transaction.
        var failed = await broken.ApproveAsync(link.Key);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        var after = await owner.QuoteAsync(quote.Id);
        Assert.Equal(("Sent", quote.Version, null), (after.Status, after.Version, after.WonAmount));
        await using var db = broken.Db(DevSeed.BoreasId);
        Assert.False(await db.QuoteApprovals.AnyAsync(Ct));
        Assert.False(await db.EventLog.AnyAsync(e => e.EventType == "quote.approved", Ct));
        Assert.Equal("Open", (await (await broken.OpenAsync(link.Key)).ReadPublicAsync()).State);
    }

    [Fact]
    public async Task StaleRevision_IsRefused_ThenShowsTheNewOne()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, "100000");
        var link = await sales.NewLinkAsync(quote.Id);
        Assert.Equal(0, (await (await api.OpenAsync(link.Key)).ReadPublicAsync()).Revision);
        var revised = await (await sales.AddRevisionAsync(quote.Id, quote.Version, "120000", api.Today().AddDays(30))).ReadQuoteAsync();
        await (await sales.SendAsync(revised.Id, revised.Version)).ReadQuoteAsync();

        var stale = await api.ApproveAsync(link.Key, 0);

        Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (stale.StatusCode, await stale.CodeAsync()));
        Assert.Equal((0, 0), await CountsAsync(quote.Id));
        var current = await (await api.OpenAsync(link.Key)).ReadPublicAsync();
        Assert.Equal(("Open", 1, "120000.00"), (current.State, current.Revision, current.Amount));
        Assert.Equal("120000.00", (await (await api.ApproveAsync(link.Key, 1)).ReadPublicAsync()).Amount);
    }

    [Fact]
    public async Task InRevisionExpiredOrClosed_CannotBeApproved()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var inRevision = await sales.SentAsync(api);
        var closed = await sales.SentAsync(api);
        var expiring = await sales.SentAsync(api, validDays: 1);
        var links = new List<(Guid QuoteId, string Key)>();
        foreach (var quote in new[] { inRevision, closed, expiring })
        {
            links.Add((quote.Id, (await sales.NewLinkAsync(quote.Id)).Key));
        }

        await (await sales.AddRevisionAsync(inRevision.Id, inRevision.Version, "90000", api.Today().AddDays(30))).ReadQuoteAsync();
        await (await sales.CloseAsync(closed.Id, closed.Version, "Abandoned")).ReadQuoteAsync();
        api.Clock.Advance(TimeSpan.FromDays(2));

        foreach (var (quoteId, key) in links)
        {
            foreach (var revision in new[] { 0, 1 })
            {
                Assert.Equal(HttpStatusCode.Conflict, (await api.ApproveAsync(key, revision)).StatusCode);
            }

            Assert.Equal((0, 0), await CountsAsync(quoteId));
        }
    }

    [Fact]
    public async Task RevokedDuringApproval_IsNotSaved()
    {
        await using var racing = new RacingApi((other, quote, now, ct) =>
            other.QuoteApprovalLinks.Where(l => l.QuoteId == quote.Id).ExecuteUpdateAsync(u => u.SetProperty(l => l.RevokedAt, now.Instant), ct));
        await racing.InitializeAsync();
        var sales = await racing.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(racing);
        var link = await sales.NewLinkAsync(quote.Id);

        // The link is revoked after the approval has read it and before it saves.
        var late = await racing.ApproveAsync(link.Key);

        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal("Sent", (await sales.QuoteAsync(quote.Id)).Status);
        await using var db = racing.Db(DevSeed.BoreasId);
        Assert.False(await db.QuoteApprovals.AnyAsync(Ct));
        Assert.False(await db.Jobs.AnyAsync(j => j.QuoteId == quote.Id, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await racing.OpenAsync(link.Key)).StatusCode);
    }

    /// <summary>Only the quote's row version stands between these and a won quote nobody should have won.</summary>
    [Theory]
    [InlineData("Lost")]
    [InlineData("InRevision")]
    public async Task QuoteChangedDuringApproval_IsNotSaved(string change)
    {
        await using var racing = new RacingApi(async (other, seen, now, ct) =>
        {
            var quote = await other.Quotes.Include(q => q.Revisions).SingleAsync(q => q.Id == seen.Id, ct);
            Assert.Null(change == "Lost"
                ? quote.Lose(LossReason.Price, now.Instant)
                : quote.AddRevision(new Money(90_000m), now.Today.AddDays(30), null, now.Instant, now.Today));
            return await other.SaveChangesAsync(ct);
        });
        await racing.InitializeAsync();
        var sales = await racing.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(racing);
        var link = await sales.NewLinkAsync(quote.Id);

        // The company closes or revises the quote after the approval has read it and before it saves.
        var late = await racing.ApproveAsync(link.Key);

        Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (late.StatusCode, await late.CodeAsync()));
        var after = await sales.QuoteAsync(quote.Id);
        Assert.Equal((change, null), (after.Status, after.WonAmount));
        await using var db = racing.Db(DevSeed.BoreasId);
        Assert.False(await db.QuoteApprovals.AnyAsync(Ct));
        Assert.False(await db.Jobs.AnyAsync(j => j.QuoteId == quote.Id, Ct));
        Assert.False(await db.EventLog.AnyAsync(e => e.EventType == "quote.approved", Ct));
    }

    [Fact]
    public async Task ApprovalRecord_RejectsUpdateDeleteTruncate()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        await (await api.ApproveAsync((await sales.NewLinkAsync(quote.Id)).Key)).ReadPublicAsync();
        await using var db = api.Db(DevSeed.BoreasId);

        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            db.QuoteApprovals.Where(a => a.QuoteId == quote.Id).ExecuteUpdateAsync(u => u.SetProperty(a => a.ApproverName, "Başka"), Ct));
        var delete = await Assert.ThrowsAsync<PostgresException>(() => db.QuoteApprovals.Where(a => a.QuoteId == quote.Id).ExecuteDeleteAsync(Ct));
        var truncate = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"TRUNCATE quote_approvals", Ct));

        Assert.All([update, delete, truncate], e => Assert.Contains("append-only", e.MessageText, StringComparison.Ordinal));
        Assert.Equal("Deniz Örnek", (await db.QuoteApprovals.AsNoTracking().SingleAsync(a => a.QuoteId == quote.Id, Ct)).ApproverName);
    }

    [Fact]
    public async Task ViewAndApproval_AreLogged_WithIpAndTime()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, "250000");
        var link = await sales.NewLinkAsync(quote.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var viewedAt = api.Clock.GetUtcNow();
        await (await api.OpenAsync(link.Key, "198.51.100.4")).ReadPublicAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var approvedAt = api.Clock.GetUtcNow();
        await (await api.ApproveAsync(link.Key, ip: "::ffff:198.51.100.5")).ReadPublicAsync();

        await using var db = api.Db(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityId == quote.Id && e.IpAddress != null).OrderBy(e => e.OccurredAt).ToListAsync(Ct);
        Assert.Equal(
            [
                ("quote.viewed", null, "Sent R0", "198.51.100.4", viewedAt),
                ("quote.approved", "Sent R0", "Won R0 250000.00", "198.51.100.5", approvedAt),
            ],
            events.Select(e => (e.EventType, e.Before, e.After, e.IpAddress, e.OccurredAt)).ToList());
        Assert.All(events, e => Assert.Equal((EventLogEntry.PublicActor, DevSeed.BoreasId, "Quote"), (e.ActorUserId, e.TenantId, e.EntityType)));
        var record = await db.QuoteApprovals.SingleAsync(a => a.QuoteId == quote.Id, Ct);
        Assert.Equal((0, new Money(250_000m), "Deniz Örnek", "198.51.100.5", approvedAt), (record.RevisionNumber, record.Amount, record.ApproverName, record.IpAddress, record.ApprovedAt));
        Assert.Equal(1, await db.EventLog.CountAsync(e => e.EventType == "job.opened" && e.ActorUserId == EventLogEntry.PublicActor && e.OccurredAt == approvedAt, Ct));
    }

    [Fact]
    public async Task Approval_WritesOnlyInTheLinksTenant()
    {
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = await boreas.GetStringAsync("/api/jobs", Ct);
        var quote = await kuzey.SentAsync(api);
        await (await api.ApproveAsync((await kuzey.NewLinkAsync(quote.Id)).Key)).ReadPublicAsync();

        Assert.Equal(before, await boreas.GetStringAsync("/api/jobs", Ct));
        Assert.Contains((await kuzey.JobsAsync()).Items, j => j.Title == quote.Title);
        await using var db = api.Db(DevSeed.BoreasId);
        Assert.False(await db.QuoteApprovals.AnyAsync(a => a.QuoteId == quote.Id, Ct));
        Assert.False(await db.EventLog.AnyAsync(e => e.EntityId == quote.Id, Ct));
        await using var own = api.Db(DevSeed.KuzeyId);
        Assert.True(await own.QuoteApprovals.AnyAsync(a => a.QuoteId == quote.Id, Ct));
    }

    private async Task<(int Approvals, int Jobs)> CountsAsync(Guid quoteId)
    {
        await using var db = api.Db(DevSeed.BoreasId);
        return (await db.QuoteApprovals.CountAsync(a => a.QuoteId == quoteId, Ct), await db.Jobs.CountAsync(j => j.QuoteId == quoteId, Ct));
    }

    /// <summary>An API whose job counter is broken: every job gets number 1.</summary>
    private sealed class SameNumberApi : PublicApi
    {
        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<IJobNumbers>();
            services.AddSingleton<IJobNumbers, AlwaysOne>();
        }

        private sealed class AlwaysOne : IJobNumbers
        {
            public Task<int> NextAsync(CancellationToken cancellationToken) => Task.FromResult(1);
        }
    }

    /// <summary>An API where the company does something else, on its own connection, in the middle of the approval.</summary>
    private sealed class RacingApi(Func<ScorecardDbContext, Quote, OrganizationNow, CancellationToken, Task<int>> interfere) : PublicApi
    {
        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<IWonQuoteJobs>();
            services.AddScoped<WonQuoteJobs>();
            services.AddScoped<IWonQuoteJobs>(sp => new InterfereFirst(sp.GetRequiredService<WonQuoteJobs>(), sp.GetRequiredService<DbContextOptions<ScorecardDbContext>>(), sp.GetRequiredService<ITenantContext>(), interfere));
        }

        private sealed class InterfereFirst(
            WonQuoteJobs jobs, DbContextOptions<ScorecardDbContext> options, ITenantContext tenant,
            Func<ScorecardDbContext, Quote, OrganizationNow, CancellationToken, Task<int>> interfere) : IWonQuoteJobs
        {
            public async Task<AppError?> AddAsync(Quote quote, RevenuePlanInput? plan, Guid actorUserId, OrganizationNow now, CancellationToken cancellationToken)
            {
                await using var other = new ScorecardDbContext(options, tenant);
                Assert.NotEqual(0, await interfere(other, quote, now, cancellationToken));
                return await jobs.AddAsync(quote, plan, actorUserId, now, cancellationToken);
            }
        }
    }
}
