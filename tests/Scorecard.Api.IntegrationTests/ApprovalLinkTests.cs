using System.Net;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0009 AC-1, AC-2 (R-1): who makes a customer link, for which quote, and how long it works.</summary>
[Trait("Category", "Integration")]
public sealed class ApprovalLinkTests(PublicApi api) : IClassFixture<PublicApi>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OwnerAndResponsibleSales_CreateLink_ForSentQuote()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var quote = await sales.SentAsync(api);

        var bySales = await sales.NewLinkAsync(quote.Id);
        var expected = api.Clock.GetUtcNow();
        Assert.Equal(expected.AddDays(21), bySales.ExpiresAt);
        Assert.Equal(new ApprovalLinkDto("Aslı Demir", expected, expected.AddDays(21)), bySales.Quote.ApprovalLink);

        var byOwner = await owner.NewLinkAsync(quote.Id);
        Assert.NotEqual(bySales.Key, byOwner.Key);
        Assert.Equal("Selim Boreas", (await sales.LinkedQuoteAsync(quote.Id)).ApprovalLink!.CreatedByName);

        // The key was in the two answers only; reading the quote again never shows it.
        var detail = await sales.GetStringAsync($"/api/quotes/{quote.Id}", Ct);
        Assert.DoesNotContain(byOwner.Key, detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftInRevisionClosedOrExpired_IsRefused()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api);
        var sent = await sales.SentAsync(api);
        await (await sales.AddRevisionAsync(sent.Id, sent.Version, "90000", api.Today().AddDays(30))).ReadQuoteAsync();
        var closed = await sales.SentAsync(api);
        await (await sales.CloseAsync(closed.Id, closed.Version, "Abandoned")).ReadQuoteAsync();
        var expiring = await sales.SentAsync(api, validDays: 1);
        api.Clock.Advance(TimeSpan.FromDays(2));

        foreach (var (id, code) in new[] { (draft.Id, "quote_not_sent"), (sent.Id, "quote_not_sent"), (closed.Id, "quote_closed"), (expiring.Id, "quote_expired") })
        {
            var refused = await (await api.SignedInClientAsync(Seed.BoreasSales)).PostLinkAsync(id);
            Assert.Equal((HttpStatusCode.Conflict, code), (refused.StatusCode, await refused.CodeAsync()));
        }

        await using var db = api.Db(DevSeed.BoreasId);
        Guid[] ids = [draft.Id, sent.Id, closed.Id, expiring.Id];
        Assert.False(await db.QuoteApprovalLinks.AnyAsync(l => ids.Contains(l.QuoteId), Ct));
    }

    [Fact]
    public async Task Finance_IsForbidden()
    {
        var quote = await (await api.SignedInClientAsync(Seed.BoreasSales)).SentAsync(api);
        foreach (var email in new[] { Seed.BoreasFinance, Seed.BoreasViewer })
        {
            var client = await api.SignedInClientAsync(email);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostLinkAsync(quote.Id)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.RevokeLinkAsync(quote.Id)).StatusCode);
        }
    }

    [Fact]
    public async Task OtherSalesAndNeighbor_GetNotFound()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);

        foreach (var email in new[] { Seed.BoreasSales2, Seed.KuzeyOwner })
        {
            var client = await api.SignedInClientAsync(email);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostLinkAsync(quote.Id)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.RevokeLinkAsync(quote.Id)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(link.Key)).StatusCode);
    }

    [Fact]
    public async Task Database_HoldsOnlyTheHash()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);

        var link = await sales.NewLinkAsync(quote.Id);

        await using var db = api.Db(DevSeed.BoreasId);
        var stored = await db.QuoteApprovalLinks.SingleAsync(l => l.QuoteId == quote.Id, Ct);
        Assert.Equal(QuoteLinkKey.Parse(link.Key)!.Hash, stored.KeyHash);
        Assert.NotEqual(link.Key, stored.KeyHash);
    }

    [Fact]
    public async Task Link_WorksUntilDay21_ThenStops()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, validDays: 60);
        var link = await sales.NewLinkAsync(quote.Id);

        api.Clock.Advance(TimeSpan.FromDays(21) - TimeSpan.FromSeconds(1));
        Assert.Equal("Open", (await (await api.OpenAsync(link.Key)).ReadPublicAsync()).State);
        api.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync(link.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.ApproveAsync(link.Key)).StatusCode);
        sales = await api.SignedInClientAsync(Seed.BoreasSales);
        Assert.Null((await sales.LinkedQuoteAsync(quote.Id)).ApprovalLink);

        // An expired link does not stand in the way of a new one.
        var renewed = await sales.NewLinkAsync(quote.Id);
        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(renewed.Key)).StatusCode);
    }

    [Fact]
    public async Task NewLinkOrRevoke_EndsTheOldOne()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);
        var first = await sales.NewLinkAsync(quote.Id);
        var second = await sales.NewLinkAsync(quote.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync(first.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(second.Key)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await sales.RevokeLinkAsync(quote.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync(second.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.ApproveAsync(second.Key)).StatusCode);

        // Revoking again changes nothing and logs nothing; the quote itself never changed.
        Assert.Equal(HttpStatusCode.OK, (await sales.RevokeLinkAsync(quote.Id)).StatusCode);
        var after = await sales.LinkedQuoteAsync(quote.Id);
        Assert.Equal((null, "Sent", quote.Version), (after.ApprovalLink, after.Status, after.Version));
        await using var db = api.Db(DevSeed.BoreasId);
        var salesId = await sales.UserIdAsync();
        var events = await db.EventLog.Where(e => e.EntityId == quote.Id && e.EventType.StartsWith("quote.link_")).OrderBy(e => e.Id).ToListAsync(Ct);
        Assert.Equal(["quote.link_created", "quote.link_created", "quote.link_revoked"], events.Select(e => e.EventType).Order(StringComparer.Ordinal));
        Assert.All(events, e => Assert.Equal(salesId, e.ActorUserId));
    }

    [Fact]
    public async Task ParallelCreates_LeaveOneActiveLink()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => sales.PostLinkAsync(quote.Id)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(responses, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict));
        await using var db = api.Db(DevSeed.BoreasId);
        Assert.Equal(1, await db.QuoteApprovalLinks.CountAsync(l => l.QuoteId == quote.Id && l.RevokedAt == null, Ct));
    }
}
