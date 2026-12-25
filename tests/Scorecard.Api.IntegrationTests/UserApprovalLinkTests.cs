using System.Net;
using System.Net.Http.Json;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>
/// B-45: whoever made a customer link knows its key. The Owner sees the links a user made that still
/// open an open quote, also when that user is closed or no longer responsible, and ends them one by one.
/// </summary>
[Trait("Category", "Integration")]
public sealed class UserApprovalLinkTests(PublicApi api) : IClassFixture<PublicApi>
{
    private sealed record UserLinkedQuoteDto(Guid LinkId, Guid QuoteId, string Number, string Title, string CustomerTitle, DateTimeOffset ExpiresAt);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> GetLinksAsync(HttpClient client, Guid userId) =>
        client.GetAsync(new Uri($"/api/users/{userId}/approval-links", UriKind.Relative), Ct);

    private static async Task<List<UserLinkedQuoteDto>> LinksAsync(HttpClient client, Guid userId)
    {
        var response = await GetLinksAsync(client, userId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<UserLinkedQuoteDto>>(QuoteCalls.Json, Ct))!;
    }

    [Fact]
    public async Task ClosedUsersLink_IsListedAfterHandOver_AndOwnerEndsIt()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var ownerId = await owner.UserIdAsync();
        var leaving = await api.ActiveUserAsync(owner, "ayrilan@boreas.test", "Sales");
        var sales = await api.SignedInWithAsync(leaving.Email, UserCalls.NewPassword);
        var quote = await sales.SentAsync(api);
        var link = await sales.NewLinkAsync(quote.Id);
        await (await owner.AssignAsync(quote.Id, quote.Version, ownerId)).ReadQuoteAsync();
        (await owner.PostUserAsync(leaving.Id, "close")).EnsureSuccessStatusCode();

        var listed = Assert.Single(await LinksAsync(owner, leaving.Id));

        Assert.Equal((quote.Id, quote.Number, quote.Title, link.ExpiresAt), (listed.QuoteId, listed.Number, listed.Title, listed.ExpiresAt));
        Assert.Equal((await owner.CustomersAsync()).Single(c => c.Id == quote.CustomerId).Title, listed.CustomerTitle);
        // The decision: the customer's link works on until the Owner ends it.
        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(link.Key)).StatusCode);
        Assert.DoesNotContain(await LinksAsync(owner, ownerId), l => l.QuoteId == quote.Id);

        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync($"/api/quotes/{quote.Id}/approval-link/revoke", new { linkId = listed.LinkId }, Ct)).StatusCode);
        Assert.Empty(await LinksAsync(owner, leaving.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await api.OpenAsync(link.Key)).StatusCode);
    }

    [Fact]
    public async Task OnlyLinksThatStillOpenAnOpenQuote_AreListed()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var maker = await api.ActiveUserAsync(owner, "baglanti@boreas.test", "Sales");
        var sales = await api.SignedInWithAsync(maker.Email, UserCalls.NewPassword);
        var open = await sales.SentAsync(api, validDays: 60);
        var inRevision = await sales.SentAsync(api, validDays: 60);
        var closed = await sales.SentAsync(api, validDays: 60);
        var replaced = await sales.SentAsync(api, validDays: 60);
        await sales.SentAsync(api, validDays: 60);
        foreach (var quote in new[] { open, inRevision, closed, replaced })
        {
            await sales.NewLinkAsync(quote.Id);
        }

        await (await sales.AddRevisionAsync(inRevision.Id, inRevision.Version, "90000", api.Today().AddDays(60))).ReadQuoteAsync();
        await (await sales.CloseAsync(closed.Id, closed.Version, "Abandoned")).ReadQuoteAsync();
        await owner.NewLinkAsync(replaced.Id);

        // In the order of the quotes' numbers.
        Assert.Equal([open.Id, inRevision.Id], (await LinksAsync(owner, maker.Id)).Select(l => l.QuoteId));

        api.Clock.Advance(TimeSpan.FromDays(21));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        Assert.Empty(await LinksAsync(owner, maker.Id));
    }

    [Fact]
    public async Task EndingAListedLink_LeavesTheOneThatReplacedIt()
    {
        // The Owner's list is a moment old: the new responsible person has sent the customer a link of their own.
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var maker = await api.ActiveUserAsync(owner, "eski@boreas.test", "Sales");
        var sales = await api.SignedInWithAsync(maker.Email, UserCalls.NewPassword);
        var quote = await sales.SentAsync(api);
        await sales.NewLinkAsync(quote.Id);
        var listed = Assert.Single(await LinksAsync(owner, maker.Id));
        var replacement = await owner.NewLinkAsync(quote.Id);

        var ended = await owner.PostAsJsonAsync($"/api/quotes/{quote.Id}/approval-link/revoke", new { linkId = listed.LinkId }, Ct);

        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(replacement.Key)).StatusCode);
        Assert.Empty(await LinksAsync(owner, maker.Id));
    }

    [Fact]
    public async Task OtherRoles_AreForbidden_AndNeighborGetsNotFound()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var salesId = await sales.UserIdAsync();
        foreach (var email in new[] { Seed.BoreasSales, Seed.BoreasFinance, Seed.BoreasViewer })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await GetLinksAsync(await api.SignedInClientAsync(email), salesId)).StatusCode);
        }

        var neighbor = await api.SignedInClientAsync(Seed.KuzeyOwner);
        Assert.Equal(HttpStatusCode.NotFound, (await GetLinksAsync(neighbor, salesId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetLinksAsync(neighbor, Guid.NewGuid())).StatusCode);
    }
}
