using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0003 AC-2…AC-4: field rules, the revision chain and closing.</summary>
[Trait("Category", "Integration")]
public sealed class QuoteLifecycleTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    public static TheoryData<string, string?, string?, int, int?, bool> InvalidFields => new()
    {
        // field, amount, title, note length, valid in days (null = none), with customer
        { "amount", "0", "Başlık", 0, 30, true },
        { "amount", "-5", "Başlık", 0, 30, true },
        { "amount", "1250.50", "Başlık", 0, 30, true },
        { "amount", "", "Başlık", 0, 30, true },
        { "title", "1000", "", 0, 30, true },
        { "title", "1000", new string('b', 201), 0, 30, true },
        { "scopeNote", "1000", "Başlık", 2001, 30, true },
        { "validUntil", "1000", "Başlık", 0, -1, true },
        { "validUntil", "1000", "Başlık", 0, null, true },
        { "customerId", "1000", "Başlık", 0, 30, false },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task Create_RejectsInvalidFields(string field, string? amount, string? title, int noteLength, int? validInDays, bool withCustomer)
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var customer = (await sales.CustomersAsync())[0];
        var before = (await sales.PipelineAsync()).Items.Count;

        var response = await sales.PostQuoteAsync(
            withCustomer ? customer.Id : null,
            title,
            amount,
            validInDays is { } days ? api.Today().AddDays(days) : null,
            noteLength == 0 ? null : new string('n', noteLength));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = await response.FieldErrorsAsync();
        Assert.Equal([field], errors.Keys);
        Assert.NotEmpty(errors[field][0]);
        Assert.Equal(before, (await sales.PipelineAsync()).Items.Count);
    }

    [Fact]
    public async Task Create_ReportsEveryInvalidFieldAtOnce()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);

        var response = await sales.PostQuoteAsync(null, "", "0", api.Today().AddDays(-1));

        var errors = await response.FieldErrorsAsync();
        Assert.Equal(["amount", "customerId", "title", "validUntil"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["Tutar 0'dan büyük olmalı."], errors["amount"]);
        Assert.Equal(["Geçerlilik tarihi bugünden önce olamaz."], errors["validUntil"]);
    }

    [Fact]
    public async Task Create_AcceptsBoundaryValues()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var salesId = await sales.UserIdAsync();
        var customer = await sales.NewCustomerAsync("Sınır Değer Ltd.");
        var title = new string('b', 200);

        var quote = await sales.NewQuoteAsync(customer.Id, title, "1", api.Today(), new string('n', 2000));

        Assert.Equal("Draft", quote.Status);
        Assert.Matches(@"^TKF-2026-\d{3}$", quote.Number);
        Assert.Equal(salesId, quote.ResponsibleUserId);
        Assert.Equal(title, quote.Title);
        var r0 = Assert.Single(quote.Revisions);
        Assert.Equal((0, "1.00", api.Today(), 2000), (r0.Number, r0.Amount, r0.ValidUntil, r0.ScopeNote!.Length));
        Assert.Null(r0.SentAt);
    }

    [Fact]
    public async Task Create_OtherTenantCustomer_IsNotFound()
    {
        var boreas = await api.SignedInClientAsync(Seed.BoreasSales);
        var kuzeyCustomer = (await (await api.SignedInClientAsync(Seed.KuzeyOwner)).CustomersAsync())[0];

        var response = await boreas.PostQuoteAsync(kuzeyCustomer.Id, "Başlık", "1000", api.Today().AddDays(10));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Draft_EditKeepsR0()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api, "450000");

        var edited = await (await sales.PutDraftAsync(draft, "480000", api.Today().AddDays(45), "Yeni başlık", "kapsam")).ReadQuoteAsync();

        Assert.Equal("Draft", edited.Status);
        var r0 = Assert.Single(edited.Revisions);
        Assert.Equal((0, "480000.00", "kapsam"), (r0.Number, r0.Amount, r0.ScopeNote));
        Assert.Equal("Yeni başlık", edited.Title);
        Assert.NotEqual(draft.Version, edited.Version);
    }

    [Fact]
    public async Task Send_ThenRevision_KeepsR0Unchanged()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api, "450000");
        var sent = await (await sales.SendAsync(draft.Id, draft.Version)).ReadQuoteAsync();
        Assert.Equal("Sent", sent.Status);

        // After sending, the draft edit is refused: a change needs a revision.
        var directEdit = await sales.PutDraftAsync(sent, "1", api.Today().AddDays(5));
        Assert.Equal(HttpStatusCode.Conflict, directEdit.StatusCode);
        Assert.Equal("quote_not_draft", await directEdit.CodeAsync());

        var revised = await (await sales.AddRevisionAsync(sent.Id, sent.Version, "420000", api.Today().AddDays(40), "saha eğitimi çıktı")).ReadQuoteAsync();
        Assert.Equal("InRevision", revised.Status);
        Assert.Equal([0, 1], revised.Revisions.Select(r => r.Number));
        Assert.Equal((sent.Revisions[0].Amount, sent.Revisions[0].ScopeNote, sent.Revisions[0].ValidUntil), (revised.Revisions[0].Amount, revised.Revisions[0].ScopeNote, revised.Revisions[0].ValidUntil));

        var editedR1 = await (await sales.PutRevisionAsync(revised.Id, revised.Version, "395000", api.Today().AddDays(40), "3 taksit")).ReadQuoteAsync();
        var resent = await (await sales.SendAsync(editedR1.Id, editedR1.Version)).ReadQuoteAsync();

        Assert.Equal("Sent", resent.Status);
        Assert.Equal("450000.00", resent.Revisions[0].Amount);
        Assert.Equal(("395000.00", "3 taksit"), (resent.Revisions[1].Amount, resent.Revisions[1].ScopeNote));
        Assert.NotNull(resent.Revisions[1].SentAt);
        var row = Assert.Single((await sales.PipelineAsync()).Items, i => i.Id == resent.Id);
        Assert.Equal(("395000.00", 1), (row.Amount, row.Revision));
    }

    [Fact]
    public async Task SecondOpenRevision_Rejected()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api);
        var revised = await (await sales.AddRevisionAsync(sent.Id, sent.Version, "90000", api.Today().AddDays(20))).ReadQuoteAsync();

        var second = await sales.AddRevisionAsync(revised.Id, revised.Version, "80000", api.Today().AddDays(20));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("revision_open", await second.CodeAsync());
        Assert.Equal(2, (await sales.QuoteAsync(sent.Id)).Revisions.Count);
    }

    [Fact]
    public async Task ExpiredDraft_CannotBeSent()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api, validDays: 0);

        api.Clock.Advance(TimeSpan.FromDays(1));
        sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var refused = await sales.SendAsync(draft.Id, draft.Version);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("quote_expired", await refused.CodeAsync());
        Assert.Equal("Draft", (await sales.QuoteAsync(draft.Id)).Status);

        var redated = await (await sales.PutDraftAsync(draft, "100000", api.Today().AddDays(14))).ReadQuoteAsync();
        var sent = await (await sales.SendAsync(redated.Id, redated.Version)).ReadQuoteAsync();
        Assert.Equal("Sent", sent.Status);
    }

    [Fact]
    public async Task Won_RecordsLastRevisionAmount()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api, "450000");
        var revised = await (await sales.AddRevisionAsync(sent.Id, sent.Version, "395000", api.Today().AddDays(30))).ReadQuoteAsync();

        var won = await (await sales.CloseAsync(revised.Id, revised.Version, "Won")).ReadQuoteAsync();

        Assert.Equal("Won", won.Status);
        Assert.Equal("395000.00", won.WonAmount);
        Assert.Null(won.AgeDays);
    }

    [Fact]
    public async Task Lost_RequiresReason()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api);

        var withoutReason = await sales.CloseAsync(sent.Id, sent.Version, "Lost");
        Assert.Equal(HttpStatusCode.BadRequest, withoutReason.StatusCode);
        Assert.Equal(["Kayıp nedeni seçin."], (await withoutReason.FieldErrorsAsync())["lossReason"]);
        Assert.Equal("Sent", (await sales.QuoteAsync(sent.Id)).Status);

        var lost = await (await sales.CloseAsync(sent.Id, sent.Version, "Lost", "Competitor")).ReadQuoteAsync();
        Assert.Equal(("Lost", "Competitor"), (lost.Status, lost.LossReason));
    }

    [Fact]
    public async Task Draft_CanOnlyBeAbandoned()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api);

        var won = await sales.CloseAsync(draft.Id, draft.Version, "Won");
        var lost = await sales.CloseAsync(draft.Id, draft.Version, "Lost", "Price");
        var abandoned = await (await sales.CloseAsync(draft.Id, draft.Version, "Abandoned")).ReadQuoteAsync();

        Assert.Equal((HttpStatusCode.Conflict, "quote_not_sent"), (won.StatusCode, await won.CodeAsync()));
        Assert.Equal(HttpStatusCode.Conflict, lost.StatusCode);
        Assert.Equal(("Abandoned", draft.Number), (abandoned.Status, abandoned.Number));
    }

    [Fact]
    public async Task Closed_IsImmutable()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var sent = await sales.SentAsync(api);
        var won = await (await sales.CloseAsync(sent.Id, sent.Version, "Won")).ReadQuoteAsync();

        HttpResponseMessage[] attempts =
        [
            await sales.AddRevisionAsync(won.Id, won.Version, "1", api.Today().AddDays(5)),
            await sales.PutDraftAsync(won, "1", api.Today().AddDays(5)),
            await sales.PutRevisionAsync(won.Id, won.Version, "1", api.Today().AddDays(5)),
            await sales.SendAsync(won.Id, won.Version),
            await sales.CloseAsync(won.Id, won.Version, "Abandoned"),
            await (await api.SignedInClientAsync(Seed.BoreasOwner)).AssignAsync(won.Id, won.Version, await sales.UserIdAsync()),
        ];

        Assert.All(attempts, a => Assert.Equal(HttpStatusCode.Conflict, a.StatusCode));
        foreach (var attempt in attempts)
        {
            Assert.Equal("quote_closed", await attempt.CodeAsync());
        }

        var after = await sales.QuoteAsync(won.Id);
        Assert.Equal(("Won", won.Version, 1), (after.Status, after.Version, after.Revisions.Count));
    }

    [Fact]
    public async Task StaleVersion_IsRefusedWithTheR11Message()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var draft = await sales.DraftAsync(api);
        await (await sales.PutDraftAsync(draft, "200000", api.Today().AddDays(10))).ReadQuoteAsync();

        var stale = await sales.PutDraftAsync(draft, "300000", api.Today().AddDays(10));

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("quote_changed", await stale.CodeAsync());
        Assert.Contains("Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.", await stale.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal("200000.00", (await sales.QuoteAsync(draft.Id)).Revisions[0].Amount);
    }
}
