using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 AC-7 (docs/security.md RBAC matrix, Teklif column): who sees and changes which quote.</summary>
[Trait("Category", "Integration")]
public sealed class QuoteAccessTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Sales_SeesOnlyOwn()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var asli = await api.SignedInClientAsync(Seed.BoreasSales);
        var asliId = await asli.UserIdAsync();
        var mine = await asli.DraftAsync(api);

        var pipeline = await asli.PipelineAsync();
        var everyone = await owner.PipelineAsync();

        Assert.Contains(pipeline.Items, i => i.Id == mine.Id);
        Assert.All(pipeline.Items, i => Assert.Equal(asliId, i.ResponsibleUserId));
        Assert.Contains(everyone.Items, i => i.ResponsibleUserId != asliId);
        Assert.Equal(pipeline.Items.Count(i => i.Status is "Draft" or "Sent" or "InRevision"), pipeline.Summary.OpenCount);
        Assert.Equal([asliId], pipeline.Responsibles.Select(r => r.Id));

        // Customers are not narrowed: Sales picks from every customer of the organization.
        Assert.Equal((await owner.CustomersAsync()).Select(c => c.Id).Order(), (await asli.CustomersAsync()).Select(c => c.Id).Order());
    }

    [Fact]
    public async Task Sales_OthersQuote_IsNotFound()
    {
        var ozan = await api.SignedInClientAsync(Seed.BoreasSales2);
        var asli = await api.SignedInClientAsync(Seed.BoreasSales);
        var other = await ozan.SentAsync(api);

        HttpResponseMessage[] attempts =
        [
            await asli.GetAsync($"/api/quotes/{other.Id}", TestContext.Current.CancellationToken),
            await asli.PutDraftAsync(other, "1", api.Today().AddDays(5)),
            await asli.SendAsync(other.Id, other.Version),
            await asli.AddRevisionAsync(other.Id, other.Version, "1", api.Today().AddDays(5)),
            await asli.PutRevisionAsync(other.Id, other.Version, "1", api.Today().AddDays(5)),
            await asli.CloseAsync(other.Id, other.Version, "Abandoned"),
        ];

        Assert.All(attempts, a => Assert.Equal(HttpStatusCode.NotFound, a.StatusCode));
        Assert.DoesNotContain((await asli.PipelineAsync()).Items, i => i.Id == other.Id);
        Assert.Empty((await asli.PipelineAsync("?q=" + other.Number)).Items);
        var untouched = await ozan.QuoteAsync(other.Id);
        Assert.Equal(("Sent", other.Version, 1), (untouched.Status, untouched.Version, untouched.Revisions.Count));
    }

    [Fact]
    public async Task Owner_Assigns_VisibilityMoves()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var asli = await api.SignedInClientAsync(Seed.BoreasSales);
        var ozan = await api.SignedInClientAsync(Seed.BoreasSales2);
        var ozanId = await ozan.UserIdAsync();
        var quote = await asli.DraftAsync(api);

        var assigned = await (await owner.AssignAsync(quote.Id, quote.Version, ozanId)).ReadQuoteAsync();

        Assert.Equal((ozanId, "Ozan Çelik"), (assigned.ResponsibleUserId, assigned.ResponsibleName));
        Assert.Equal(HttpStatusCode.OK, (await ozan.GetAsync($"/api/quotes/{quote.Id}", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Contains((await ozan.PipelineAsync()).Items, i => i.Id == quote.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await asli.GetAsync($"/api/quotes/{quote.Id}", TestContext.Current.CancellationToken)).StatusCode);
        Assert.DoesNotContain((await asli.PipelineAsync()).Items, i => i.Id == quote.Id);

        // Only the owner hands quotes over (R-7).
        var bySales = await ozan.AssignAsync(quote.Id, assigned.Version, await asli.UserIdAsync());
        Assert.Equal(HttpStatusCode.Forbidden, bySales.StatusCode);
    }

    [Fact]
    public async Task Assign_ToFinanceOrOtherTenant_Rejected()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var quote = await owner.DraftAsync(api);
        Guid[] targets =
        [
            await (await api.SignedInClientAsync(Seed.BoreasFinance)).UserIdAsync(),
            await (await api.SignedInClientAsync(Seed.BoreasViewer)).UserIdAsync(),
            await (await api.SignedInClientAsync(Seed.KuzeySales)).UserIdAsync(),
            await (await api.SignedInClientAsync(Seed.KuzeyOwner)).UserIdAsync(),
            Guid.CreateVersion7(),
        ];

        foreach (var target in targets)
        {
            var response = await owner.AssignAsync(quote.Id, quote.Version, target);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("userId", (await response.FieldErrorsAsync()).Keys);
        }

        var after = await owner.QuoteAsync(quote.Id);
        Assert.Equal((quote.ResponsibleUserId, quote.Version), (after.ResponsibleUserId, after.Version));
    }

    [Fact]
    public async Task Assign_StaleVersion_IsRefused_NothingWritten()
    {
        // Spec 0004 AC-5: the quote changed after the owner opened the dialog.
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var asli = await api.SignedInClientAsync(Seed.BoreasSales);
        var ozanId = await (await api.SignedInClientAsync(Seed.BoreasSales2)).UserIdAsync();
        var stale = await asli.DraftAsync(api);
        var sent = await (await asli.SendAsync(stale.Id, stale.Version)).ReadQuoteAsync();

        var response = await owner.AssignAsync(stale.Id, stale.Version, ozanId);

        Assert.Equal((HttpStatusCode.Conflict, "quote_changed"), (response.StatusCode, await response.CodeAsync()));
        var after = await owner.QuoteAsync(stale.Id);
        Assert.Equal((stale.ResponsibleUserId, sent.Version), (after.ResponsibleUserId, after.Version));
    }

    [Fact]
    public async Task Assignees_AreOwnOwnersAndSalesOnly()
    {
        // Spec 0004 AC-4, AC-6: the users table has no query filter, so the exact list is the proof.
        var boreas = await api.SignedInClientAsync(Seed.BoreasOwner);
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyOwner);

        Assert.Equal([("Aslı Demir", "Sales"), ("Ozan Çelik", "Sales"), ("Selim Boreas", "Owner")], (await boreas.AssigneesAsync()).Select(a => (a.Name, a.Role)));
        Assert.Equal([("Elif Şahin", "Sales"), ("Kerem Kuzey", "Owner")], (await kuzey.AssigneesAsync()).Select(a => (a.Name, a.Role)));

        var response = await boreas.GetAsync("/api/quotes/assignees", TestContext.Current.CancellationToken);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("@", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Seed.BoreasSales)]
    [InlineData(Seed.BoreasFinance)]
    [InlineData(Seed.BoreasViewer)]
    public async Task Assignees_ForbiddenForOtherRoles(string email)
    {
        var client = await api.SignedInClientAsync(email);

        var response = await client.GetAsync("/api/quotes/assignees", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Finance_ReadsAll_WritesForbidden()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var quote = await owner.SentAsync(api);
        var customer = (await owner.CustomersAsync())[0];

        Assert.Equal((await owner.PipelineAsync()).Items.Select(i => i.Id), (await finance.PipelineAsync()).Items.Select(i => i.Id));
        Assert.Equal(quote.Number, (await finance.QuoteAsync(quote.Id)).Number);
        Assert.Equal((await owner.CustomersAsync()).Select(c => c.Id), (await finance.CustomersAsync()).Select(c => c.Id));

        HttpResponseMessage[] writes =
        [
            await finance.PostQuoteAsync(customer.Id, "Finans teklifi", "1000", api.Today().AddDays(5)),
            await finance.PutDraftAsync(quote, "1", api.Today().AddDays(5)),
            await finance.SendAsync(quote.Id, quote.Version),
            await finance.AddRevisionAsync(quote.Id, quote.Version, "1", api.Today().AddDays(5)),
            await finance.PutRevisionAsync(quote.Id, quote.Version, "1", api.Today().AddDays(5)),
            await finance.CloseAsync(quote.Id, quote.Version, "Won"),
            await finance.AssignAsync(quote.Id, quote.Version, await owner.UserIdAsync()),
            await finance.PostCustomerAsync("Finans Müşterisi"),
            await finance.PutCustomerAsync(customer.Id, "Yeni unvan"),
        ];

        Assert.All(writes, w => Assert.Equal(HttpStatusCode.Forbidden, w.StatusCode));
        Assert.Equal(("Sent", quote.Version), ((await owner.QuoteAsync(quote.Id)).Status, (await owner.QuoteAsync(quote.Id)).Version));
    }

    [Fact]
    public async Task Viewer_Forbidden()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var viewer = await api.SignedInClientAsync(Seed.BoreasViewer);
        var quote = (await owner.PipelineAsync()).Items[0];
        var customer = (await owner.CustomersAsync())[0];

        HttpResponseMessage[] calls =
        [
            await viewer.GetAsync("/api/quotes", TestContext.Current.CancellationToken),
            await viewer.GetAsync($"/api/quotes/{quote.Id}", TestContext.Current.CancellationToken),
            await viewer.GetAsync("/api/customers", TestContext.Current.CancellationToken),
            await viewer.PostQuoteAsync(customer.Id, "Görüntüleyici", "1000", api.Today().AddDays(5)),
            await viewer.SendAsync(quote.Id, quote.Version),
            await viewer.PostCustomerAsync("Görüntüleyici Müşterisi"),
        ];

        Assert.All(calls, c => Assert.Equal(HttpStatusCode.Forbidden, c.StatusCode));
    }
}
