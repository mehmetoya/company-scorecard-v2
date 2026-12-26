using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-1, AC-2, AC-3, AC-6 and AC-8 for open quotes. Today is 20.12.2026.</summary>
[Trait("Category", "Integration")]
public sealed class ImportQuotesTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Preview_WritesNothing_SaveShowsUpInPipelineAndScorecard()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var (total, count) = await sales.OpenPipelineAsync();
        var file = ImportCalls.Quotes(
            ["vega lojistik", "Hat kontrol yazılımı", "480.000", "15.01.2027", null, null, "Kurulum dahil"],
            ["Doruk Gıda", "Depo takip", 1250000, new DateTime(2027, 1, 31), new DateTime(2026, 12, 2), "ASLI@boreas.test", null]);

        var preview = await sales.PreviewAsync("quotes", file);

        Assert.Equal((2, 0, 0), preview.Counts);
        Assert.Equal("1730000.00", preview.NewTotal);
        Assert.Equal(["Doruk Gıda", "Depo takip", "1250000.00", "2027-01-31", "2026-12-02", "ASLI@boreas.test", null], preview.Rows[1].Cells);
        Assert.Equal((total, count), await sales.OpenPipelineAsync());

        Assert.True((await sales.ImportAsync("quotes", file)).Saved);

        Assert.Equal((Plus(total, 1_730_000m), count + 2), await sales.OpenPipelineAsync());
        var items = (await sales.PipelineAsync()).Items;
        var draft = items.Single(q => q.Title == "Hat kontrol yazılımı");
        Assert.Equal(("TKF-2026-005", "Vega Lojistik", "480000.00", "Draft"), (draft.Number, draft.CustomerTitle, draft.Amount, draft.Status));
        Assert.Equal("Kurulum dahil", (await sales.QuoteAsync(draft.Id)).Revisions[0].ScopeNote);
        Assert.Equal(("TKF-2026-006", "Sent"), items.Where(q => q.Title == "Depo takip").Select(q => (q.Number, q.Status)).Single());
        // The next quote opened by hand goes on from there.
        Assert.Equal("TKF-2026-007", (await sales.DraftAsync(api)).Number);
    }

    [Fact]
    public async Task SentDate_GivesSentQuoteWithItsAge()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.ImportAsync("quotes", ImportCalls.Quotes(
            ["Vega Lojistik", "Eski", 96000, "10.12.2026", "20.11.2026"],
            ["Vega Lojistik", "Bugün", 96000, "20.12.2026", "20.12.2026"]));

        var items = (await owner.PipelineAsync()).Items;
        var old = items.Single(q => q.Title == "Eski");
        Assert.Equal(("Sent", 30, true), (old.Status, old.AgeDays, old.Expired));
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero), (await owner.QuoteAsync(old.Id)).Revisions[0].SentAt);
        Assert.Equal(("Sent", 0, false), items.Where(q => q.Title == "Bugün").Select(q => (q.Status, q.AgeDays, q.Expired)).Single());
    }

    [Fact]
    public async Task Errors_NameRowColumnAndValue_AndNothingIsSaved()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var before = (await owner.PipelineAsync()).Items.Count;
        var file = ImportCalls.Quotes(
            ["Vega Lojistik", "Doğru", "100", "15.01.2027"],
            ["Vega Otomasyon", "Kuruşlu", "12.500,75", "31.02.2027"],
            ["Vega Otomasyon", "Müşterisi yok", "100", "15.01.2027"],
            ["Vega Lojistik", "Geçmiş taslak", "100", "19.12.2026"],
            ["Vega Lojistik", "Yarın gönderilmiş", "100", "15.01.2027", "21.12.2026"],
            ["Vega Lojistik", "Önce bitmiş", "100", "01.12.2026", "02.12.2026"],
            ["Vega Lojistik", "Yabancı", "100", "15.01.2027", null, "murat@boreas.test"],
            [null, null, null, null, null, null, "yalnız not"]);

        var preview = await owner.PreviewAsync("quotes", file);
        var saved = await owner.ImportAsync("quotes", file);

        ImportErrorDto[] expected =
        [
            new(3, "A", "Müşteri", "Vega Otomasyon", "Bu unvanda müşteri yok. Önce müşteriyi ekleyin ya da unvanı düzeltin."),
            new(3, "C", "Tutar", "12.500,75", "Tutar kuruşsuz, tam lira olmalı."),
            new(3, "D", "Geçerlilik tarihi", "31.02.2027", "Tarihi gün.ay.yıl biçiminde yazın: 31.12.2026."),
            new(4, "A", "Müşteri", "Vega Otomasyon", "Bu unvanda müşteri yok. Önce müşteriyi ekleyin ya da unvanı düzeltin."),
            new(5, "D", "Geçerlilik tarihi", "19.12.2026", "Gönderilmemiş teklifin geçerlilik tarihi bugünden önce olamaz."),
            new(6, "E", "Gönderim tarihi", "21.12.2026", "Gönderim tarihi bugünden sonra olamaz."),
            new(7, "D", "Geçerlilik tarihi", "01.12.2026", "Geçerlilik tarihi gönderim tarihinden önce olamaz."),
            new(8, "F", "Sorumlu e-postası", "murat@boreas.test", "Bu e-postayla etkin bir Sahip ya da Satış kullanıcısı yok."),
            new(9, "A", "Müşteri", "", "Müşterinin unvanını girin."),
            new(9, "B", "Teklif başlığı", "", "Başlık girin."),
            new(9, "C", "Tutar", "", "Tutar girin."),
            new(9, "D", "Geçerlilik tarihi", "", "Geçerlilik tarihi girin."),
        ];
        Assert.Equal(expected, preview.Errors);
        Assert.Equal(expected, saved.Errors);
        Assert.False(saved.Saved);
        Assert.Equal(before, (await owner.PipelineAsync()).Items.Count);
        // Nothing was numbered either.
        Assert.Equal("TKF-2026-005", (await owner.DraftAsync(api)).Number);
    }

    [Fact]
    public async Task RowWithSeveralProblems_ListsAllOfThem_AndNoneItDoesNotHave()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var report = await owner.PreviewAsync("quotes", ImportCalls.Quotes(
            ["Yok Ltd", null, "1.5", "31.02.2027", "21.12.2026", "yok@boreas.test"],
            // A wrong sending date says nothing about the validity: the quote may have been sent.
            ["Vega Lojistik", "Gönderimi bozuk", "100", "19.12.2026", "2.12"],
            [new string('u', 201), "Uzun unvan", "100", "19.12.2026"],
            ["Vega Lojistik", "Tutarı bozuk", "1.5", "01.12.2026", "02.12.2026"]));

        Assert.Equal(
            [
                (2, "A"), (2, "B"), (2, "C"), (2, "D"), (2, "E"), (2, "F"),
                (3, "E"),
                (4, "A"), (4, "D"),
                (5, "C"), (5, "D"),
            ],
            report.Errors.Select(e => (e.Row, e.Column)));
        Assert.Equal("Gönderim tarihi bugünden sonra olamaz.", report.Errors[4].Message);
        Assert.Equal("Unvan en çok 200 karakter olabilir.", report.Errors[7].Message);
    }

    [Fact]
    public async Task RowThatDiffersInOneValue_IsNew()
    {
        // What the import key holds (plan 0012, R-3): a value left out of it would lose the changed row in silence.
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        object?[] row = ["Vega Lojistik", "Bakım", "100", "15.01.2027", "02.12.2026", Seed.BoreasSales, "Not"];
        object?[][] changed = [.. new object?[] { "Doruk Gıda", "Bakım 2", "101", "16.01.2027", "03.12.2026", Seed.BoreasSales2, "Not 2" }
            .Select((value, column) => row.Select((old, i) => i == column ? value : old).ToArray())];
        Assert.True((await owner.ImportAsync("quotes", ImportCalls.Quotes(row))).Saved);

        Assert.Equal((0, 1, 0), (await owner.PreviewAsync("quotes", ImportCalls.Quotes(row))).Counts);
        Assert.Equal(7, changed.Length);
        foreach (var other in changed)
        {
            // Each in a file of its own: beside the saved row it would count as its repeat, which is new anyway.
            Assert.Equal((string.Join('|', other), (1, 0, 0)), (string.Join('|', other), (await owner.PreviewAsync("quotes", ImportCalls.Quotes(other))).Counts));
        }
    }

    [Fact]
    public async Task SameFileAgain_AddsNothing()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        object?[] row = ["Vega Lojistik", "Yıllık bakım", "96.000", "15.01.2027", null, null, null];
        // The same row twice is two quotes; saved again by Excel, with a third one, only that is new.
        var first = await owner.ImportAsync("quotes", ImportCalls.Quotes(row, row));
        var again = await owner.ImportAsync("quotes", ImportCalls.Quotes(row, row));
        var typed = await owner.ImportAsync("quotes", ImportCalls.Quotes(
            row, ["VEGA LOJİSTİK", "Yıllık bakım", 96000, new DateTime(2027, 1, 15), null, null, null], ["Vega Lojistik", "Yeni", "1", "15.01.2027"]));

        Assert.Equal((2, 0, 0), first.Counts);
        Assert.Equal((false, 0, 2), (again.Saved, again.NewCount, again.SkippedCount));
        Assert.Equal((1, 2, 0), typed.Counts);
        Assert.Equal(2, (await owner.PipelineAsync()).Items.Count(q => q.Title == "Yıllık bakım"));
    }

    [Fact]
    public async Task ImportedRow_IsSkipped_AlsoWhenItWouldBreakARuleToday()
    {
        // Its validity has passed, its customer has another title and its responsible is gone (plan 0012, R-15).
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var leaving = await api.ActiveUserAsync(owner, "giden@boreas.test", "Sales");
        object?[] row = ["Doruk Gıda", "Eskiyen", "100", "21.12.2026", null, "giden@boreas.test"];
        await owner.ImportAsync("quotes", ImportCalls.Quotes(row));
        var doruk = (await owner.CustomersAsync()).Single(c => c.Title == "Doruk Gıda");
        (await owner.PutCustomerAsync(doruk.Id, "Doruk Tarım")).EnsureSuccessStatusCode();
        (await owner.PostUserAsync(leaving.Id, "close")).EnsureSuccessStatusCode();
        api.MoveTo(new DateTime(2026, 12, 28, 12, 0, 0));
        owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var saved = await owner.ImportAsync("quotes", ImportCalls.Quotes(row, ["Doruk Tarım", "Yeni", "200", "15.01.2027"]));

        Assert.True(saved.Saved);
        Assert.Equal((1, 1, 0), saved.Counts);
    }

    [Fact]
    public async Task Sales_CannotImportForSomeoneElse()
    {
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var others = ImportCalls.Quotes(
            ["Vega Lojistik", "Başkasının", "100", "15.01.2027", null, Seed.BoreasSales2],
            ["Vega Lojistik", "Kimsenin", "100", "15.01.2027", null, "yok@boreas.test"]);

        var refused = await sales.ImportAsync("quotes", others);
        var own = await sales.ImportAsync("quotes", ImportCalls.Quotes(["Vega Lojistik", "Benim", "100", "15.01.2027", null, Seed.BoreasSales]));
        var handed = await owner.ImportAsync("quotes", ImportCalls.Quotes(["Vega Lojistik", "Ozan'ın", "100", "15.01.2027", null, Seed.BoreasSales2]));

        // One answer for both: an address with an account does not show.
        const string OnlyYours = "Yalnız kendi teklifinizi aktarabilirsiniz. Hücreyi boş bırakın ya da kendi e-postanızı yazın.";
        Assert.False(refused.Saved);
        Assert.Equal([(2, "F", OnlyYours), (3, "F", OnlyYours)], refused.Errors.Select(e => (e.Row, e.Column, e.Message)));
        Assert.True(own.Saved && handed.Saved);
        var items = (await owner.PipelineAsync()).Items;
        Assert.Equal("Aslı Demir", items.Single(q => q.Title == "Benim").ResponsibleName);
        Assert.Equal("Ozan Çelik", items.Single(q => q.Title == "Ozan'ın").ResponsibleName);
    }

    [Fact]
    public async Task Sales_DoesNotLearnWhatOthersImported()
    {
        // B-49: whoever knew every value of a colleague's row was told "imported before".
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        var sales = await api.SignedInClientAsync(Seed.BoreasSales);
        object?[] ozans = ["Vega Lojistik", "Ozan'ın", "777000", "15.01.2027", null, Seed.BoreasSales2];
        object?[] owners = ["Vega Lojistik", "Sahip'in", "888000", "15.01.2027"];
        object?[] aslis = ["Vega Lojistik", "Aslı'nın", "999000", "15.01.2027", null, "ASLI@boreas.test"];
        Assert.True((await owner.ImportAsync("quotes", ImportCalls.Quotes(ozans, owners, aslis))).Saved);

        var known = await sales.PreviewAsync("quotes", ImportCalls.Quotes(ozans));
        var guessed = await sales.PreviewAsync("quotes", ImportCalls.Quotes([.. ozans[..2], "778000", .. ozans[3..]]));

        Assert.Equal((0, 0, 1), known.Counts);
        Assert.Equal(guessed.Errors.Single() with { Value = "" }, known.Errors.Single() with { Value = "" });
        // A blank responsible is the uploader: the Owner's row is not the row of Sales, which is new and saved.
        var own = ImportCalls.Quotes(owners);
        Assert.Equal((1, 0, 0), (await sales.ImportAsync("quotes", own)).Counts);
        Assert.Equal((0, 1, 0), (await sales.PreviewAsync("quotes", own)).Counts);
        // Their own quote they may know, whoever imported it and however the row names them.
        Assert.Equal((0, 1, 0), (await sales.PreviewAsync("quotes", ImportCalls.Quotes(aslis))).Counts);
        Assert.Equal((0, 1, 0), (await sales.PreviewAsync("quotes", ImportCalls.Quotes(aslis[..5]))).Counts);
        // For the Owner too a blank responsible is the Owner: what Sales imported for themselves is another row.
        var forSales = ImportCalls.Quotes(["Vega Lojistik", "Satış'ın kendisi", "1000", "15.01.2027"]);
        Assert.True((await sales.ImportAsync("quotes", forSales)).Saved);
        Assert.Equal((1, 0, 0), (await owner.PreviewAsync("quotes", forSales)).Counts);
        // The Owner sees all quotes, and is told.
        Assert.Equal((0, 3, 0), (await owner.PreviewAsync("quotes", ImportCalls.Quotes(ozans, owners, aslis))).Counts);
    }

    [Fact]
    public async Task BlankResponsible_IsTheUploader_WhateverTheirRole()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await api.ActiveUserAsync(owner, "yukselen@boreas.test", "Sales");
        var file = ImportCalls.Quotes(["Vega Lojistik", "Terfi", "100", "15.01.2027"]);
        var named = ImportCalls.Quotes(["Vega Lojistik", "Terfi", "100", "15.01.2027", null, "Yukselen@boreas.test"]);
        var before = await api.SignedInWithAsync("yukselen@boreas.test", UserCalls.NewPassword);
        Assert.True((await before.ImportAsync("quotes", file)).Saved);

        (await owner.PutRoleAsync((await owner.UserAsync("yukselen@boreas.test")).Id, "Owner")).EnsureSuccessStatusCode();
        var after = await api.SignedInWithAsync("yukselen@boreas.test", UserCalls.NewPassword);

        // The same person and the same row: neither the new role nor writing the address out makes a second quote.
        Assert.Equal((0, 1, 0), (await after.PreviewAsync("quotes", file)).Counts);
        Assert.Equal((0, 1, 0), (await after.PreviewAsync("quotes", named)).Counts);
    }

    [Fact]
    public async Task EventsAreLogged()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);
        await owner.ImportAsync("quotes", ImportCalls.Quotes(
            ["Vega Lojistik", "Taslak olan", "100", "15.01.2027"],
            ["Vega Lojistik", "Gönderilmiş olan", "100", "15.01.2027", "02.12.2026"]));

        var items = (await owner.PipelineAsync()).Items;
        var ownerId = await owner.UserIdAsync();
        Assert.Equal([("quote.opened", null, "Draft R0", ownerId)], await EventsAsync(items.Single(q => q.Title == "Taslak olan").Id));
        Assert.Equal(
            [("quote.opened", null, "Draft R0", ownerId), ("quote.sent", "Draft R0", "Sent R0 on 2026-12-02", ownerId)],
            await EventsAsync(items.Single(q => q.Title == "Gönderilmiş olan").Id));
        await using var db = api.DbOf(DevSeed.BoreasId);
        Assert.Equal("quotes: 2 added, 0 skipped", (await db.EventLog.SingleAsync(e => e.EventType == "import.completed", Ct)).After);
    }

    private static string Plus(string amount, decimal more) =>
        (decimal.Parse(amount, CultureInfo.InvariantCulture) + more).ToString("0.00", CultureInfo.InvariantCulture);

    private async Task<List<(string Type, string? Before, string? After, Guid Actor)>> EventsAsync(Guid id)
    {
        await using var db = api.DbOf(DevSeed.BoreasId);
        var events = await db.EventLog.Where(e => e.EntityId == id).OrderBy(e => e.EventType).ToListAsync(Ct);
        return [.. events.Select(e => (e.EventType, e.Before, e.After, e.ActorUserId))];
    }
}
