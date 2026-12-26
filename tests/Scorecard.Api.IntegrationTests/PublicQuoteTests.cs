using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Scorecard.Api.Endpoints;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0009 AC-3, AC-5, AC-9 (R-2, R-5): what the customer sees, and only that.</summary>
[Trait("Category", "Integration")]
public sealed class PublicQuoteTests(PublicApi api) : IClassFixture<PublicApi>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_ReturnsExactlyThePublicFields()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var customer = await sales.NewCustomerAsync("Gizli Müşteri " + Guid.NewGuid().ToString("N")[..6]);
        var draft = await sales.NewQuoteAsync(customer.Id, "Yıllık Bakım", "480000", api.Today().AddDays(30), "12 ay bakım");
        var quote = await (await sales.SendAsync(draft.Id, draft.Version)).ReadQuoteAsync();
        var link = await sales.NewLinkAsync(quote.Id);

        var response = await api.OpenAsync(link.Key);
        var text = await response.Content.ReadAsStringAsync(Ct);

        using var body = JsonDocument.Parse(text);
        Assert.Equal(
            ["amount", "approval", "linkExpiresAt", "number", "organization", "revision", "scopeNote", "state", "title", "validUntil"],
            body.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            new PublicQuoteDto("Open", Seed.BoreasName, quote.Number, "Yıllık Bakım", 0, "480000.00", "12 ay bakım", api.Today().AddDays(30), link.ExpiresAt, null),
            await response.ReadPublicAsync());
        foreach (var hidden in new[] { quote.Id.ToString(), customer.Id.ToString(), customer.Title, quote.ResponsibleUserId.ToString(), quote.ResponsibleName })
        {
            Assert.DoesNotContain(hidden, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task OpenRevision_IsNotLeaked()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, "100000");
        var link = await sales.NewLinkAsync(quote.Id);
        var revised = await (await sales.AddRevisionAsync(quote.Id, quote.Version, "77777", api.Today().AddDays(45), "gizli not")).ReadQuoteAsync();

        var updating = await (await api.OpenAsync(link.Key)).ReadPublicAsync();
        Assert.Equal(("Updating", 0, "100000.00", null, api.Today().AddDays(30)), (updating.State, updating.Revision, updating.Amount, updating.ScopeNote, updating.ValidUntil));

        // Closed by the company with the revision still unsent: still the last sent one.
        await (await sales.CloseAsync(revised.Id, revised.Version, "Won")).ReadQuoteAsync();
        var closed = await (await api.OpenAsync(link.Key)).ReadPublicAsync();
        Assert.Equal(("Closed", 0, "100000.00", null), (closed.State, closed.Revision, closed.Amount, closed.Approval));
    }

    [Fact]
    public async Task State_TellsWhyApprovalIsClosed()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var quote = await sales.SentAsync(api, validDays: 3);
        var link = await sales.NewLinkAsync(quote.Id);

        async Task<string> StateAsync() => (await (await api.OpenAsync(link.Key)).ReadPublicAsync()).State;

        Assert.Equal("Open", await StateAsync());

        // Valid through its last day in Istanbul: 21:00 UTC is already the next day there.
        api.MoveTo(api.Today().AddDays(3).ToDateTime(new TimeOnly(23, 59)));
        Assert.Equal("Open", await StateAsync());
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal("Expired", await StateAsync());

        sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var expired = await sales.QuoteAsync(quote.Id);
        var revised = await (await sales.AddRevisionAsync(expired.Id, expired.Version, "90000", api.Today().AddDays(10))).ReadQuoteAsync();
        Assert.Equal("Updating", await StateAsync());
        var sent = await (await sales.SendAsync(revised.Id, revised.Version)).ReadQuoteAsync();
        Assert.Equal("Open", await StateAsync());
        await (await sales.CloseAsync(sent.Id, sent.Version, "Lost", "Price")).ReadQuoteAsync();
        Assert.Equal("Closed", await StateAsync());
    }

    [Fact]
    public async Task Key_OpensOnlyItsOwnTenantsQuote()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);
        var boreasQuote = await boreas.SentAsync(api, "111000");
        var kuzeyQuote = await kuzey.SentAsync(api, "222000");
        var boreasLink = await boreas.NewLinkAsync(boreasQuote.Id);
        var kuzeyLink = await kuzey.NewLinkAsync(kuzeyQuote.Id);

        var seenOfBoreas = await (await api.OpenAsync(boreasLink.Key)).ReadPublicAsync();
        var seenOfKuzey = await (await api.OpenAsync(kuzeyLink.Key)).ReadPublicAsync();

        Assert.Equal((Seed.BoreasName, boreasQuote.Title, "111000.00"), (seenOfBoreas.Organization, seenOfBoreas.Title, seenOfBoreas.Amount));
        Assert.Equal((Seed.KuzeyName, kuzeyQuote.Title, "222000.00"), (seenOfKuzey.Organization, seenOfKuzey.Title, seenOfKuzey.Amount));

        // A key is no sign-in, and a sign-in is no key: neither opens the other's endpoints.
        using var asKey = new HttpRequestMessage(HttpMethod.Get, "/api/quotes");
        asKey.Headers.TryAddWithoutValidation("Authorization", "QuoteKey " + boreasLink.Key);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateHttpsClient().SendAsync(asKey, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await kuzey.GetAsync(new Uri("/public/quote", UriKind.Relative), Ct)).StatusCode);

        // The neighbor's token next to the key does not change whose quote it is.
        using var both = new HttpRequestMessage(HttpMethod.Get, "/public/quote");
        both.Headers.TryAddWithoutValidation("Authorization", [kuzey.DefaultRequestHeaders.Authorization!.ToString(), "QuoteKey " + boreasLink.Key]);
        var mixed = await api.CreateHttpsClient().SendAsync(both, Ct);
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
    }

    /// <summary>Every endpoint the API has, so a new one is covered without a change here (spec 0010's included).</summary>
    [Fact]
    public async Task KeyOpensNoInternalEndpoint()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var link = await owner.NewLinkAsync((await owner.SentAsync(api)).Id);
        var invitation = await owner.InviteAsync("anahtar@boreas.test");
        var usersBefore = await owner.GetStringAsync("/api/users", Ct);
        var client = api.CreateHttpsClient(handleCookies: false);
        var tried = new List<string>();

        foreach (var endpoint in api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            if (endpoint.Metadata.GetMetadata<TenancyMetadata>()!.Tenancy is Tenancy.PublicLink or Tenancy.Anonymous)
            {
                continue;
            }

            var path = endpoint.RoutePattern.RawText!.Replace("{id}", invitation.User.Id.ToString(), StringComparison.Ordinal).Replace("{lineId}", Guid.NewGuid().ToString(), StringComparison.Ordinal);
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            {
                foreach (var scheme in new[] { "QuoteKey", "Bearer" })
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), path);
                    request.Headers.TryAddWithoutValidation("Authorization", $"{scheme} {link.Key}");
                    var status = (await client.SendAsync(request, Ct)).StatusCode;
                    Assert.True(status == HttpStatusCode.Unauthorized, $"{method} {path} answered {(int)status} to a link's key as {scheme}");
                }

                tried.Add($"{method} {endpoint.RoutePattern.RawText}");
            }
        }

        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal)
            {
                "GET /api/quotes", "GET /api/users", "POST /api/users", "PUT /api/users/{id}/role", "POST /api/users/{id}/close",
                "POST /api/users/{id}/reopen", "POST /api/users/{id}/invitation", "POST /api/users/{id}/password-link",
                "POST /api/users/{id}/cancel-invitation",
            },
            tried.Select(t => t.TrimEnd('/')).ToHashSet(StringComparer.Ordinal));
        Assert.Equal(usersBefore, await owner.GetStringAsync("/api/users", Ct));

        // Both kinds of link carry a key: neither opens the other's page.
        foreach (var refused in new[] { await api.OpenLinkAsync(link.Key), await api.SetPasswordAsync(link.Key), await api.OpenAsync(invitation.Key), await api.ApproveAsync(invitation.Key) })
        {
            Assert.Equal((HttpStatusCode.NotFound, "link_invalid"), (refused.StatusCode, await refused.CodeAsync()));
        }

        Assert.Equal(HttpStatusCode.OK, (await api.OpenAsync(link.Key)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.OpenLinkAsync(invitation.Key)).StatusCode);
    }
}
