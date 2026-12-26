using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Scorecard.Api.IntegrationTests.Infrastructure;
using Scorecard.Infrastructure.Seeding;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0012 AC-1…AC-4 for expenses.</summary>
[Trait("Category", "Integration")]
public sealed class ImportExpensesTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task Saved_ExpensesCountInListAndScorecard()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var file = ImportCalls.Expenses(
            ["01.12.2026", "kira", "18.000,50", "Ofis kirası", "Aylık", "06.2027"],
            ["10.12.2026", "Pazarlama", 12000, null, null, null]);

        var preview = await finance.PreviewAsync("expenses", file);
        Assert.Equal(("30000.50", 0), (preview.NewTotal, (await finance.ExpensesAsync("2026-12")).Items.Count));
        Assert.Equal(["2026-12-01", "kira", "18000.50", "Ofis kirası", "Aylık", "2027-06"], preview.Rows[0].Cells);
        Assert.True((await finance.ImportAsync("expenses", file)).Saved);

        var december = await finance.ExpensesAsync("2026-12");
        Assert.Equal("30000.50", december.MonthTotal);
        var rent = december.Items.Single(e => e.CategoryName == "Kira");
        Assert.Equal(("Monthly", "2027-06", "Ofis kirası"), (rent.Recurrence, rent.LastMonth, rent.Description));
        Assert.Equal("18000.50", (await finance.ExpensesAsync("2027-06")).MonthTotal);
        Assert.Equal("30000.50", (await finance.ScorecardExpensesAsync()).MonthExpense);
        await using var db = api.DbOf(DevSeed.BoreasId);
        var added = await db.EventLog.Where(e => e.EventType == "expense.added").Select(e => e.After).ToListAsync(Ct);
        Assert.Contains("2026-12-01 Kira 18000.50 monthly until 2027-06: Ofis kirası", added);
        Assert.Equal("expenses: 2 added, 0 skipped", (await db.EventLog.SingleAsync(e => e.EventType == "import.completed", Ct)).After);
    }

    [Fact]
    public async Task Errors_NameRowColumnAndValue_AndNothingIsSaved()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var file = ImportCalls.Expenses(
            ["01.12.2026", "Kira", "100"],
            ["01.12.26", "Kira", "1,234.56"],
            ["01.12.2026", "Uzay", "100"],
            ["01.12.2026", "Kira", "0", null, "Haftalık"],
            ["01.12.2026", "Kira", "100", null, "Yok", "06.2027"],
            ["01.12.2026", "Kira", "100", null, "Aylık", "11.2026"],
            ["01.12.1999", null, "1,005", null, null, "Haziran"]);

        var saved = await finance.ImportAsync("expenses", file);

        Assert.Equal(
            [
                new(3, "A", "Tarih", "01.12.26", "Tarihi gün.ay.yıl biçiminde yazın: 31.12.2026."),
                new(3, "C", "Tutar", "1,234.56", "Tutarı 1.234,56 biçiminde yazın."),
                new(4, "B", "Kategori", "Uzay", "Bu adda kategori yok. Önce Giderler ekranında ekleyin ya da adı düzeltin."),
                new(5, "C", "Tutar", "0", "Tutar 0'dan büyük olmalı."),
                new(5, "E", "Tekrar", "Haftalık", "Yok ya da Aylık yazın."),
                new(6, "F", "Son ay", "06.2027", "Son ay yalnız aylık giderde seçilir."),
                new(7, "F", "Son ay", "11.2026", "Son ay başlangıç ayından önce olamaz."),
                new(8, "A", "Tarih", "01.12.1999", "Tarih 2000 ile 2099 arasında olmalı."),
                new(8, "B", "Kategori", "", "Kategori girin."),
                new(8, "C", "Tutar", "1,005", "Tutarı 1.234,56 biçiminde yazın."),
                new(8, "F", "Son ay", "Haziran", "Ayı ay.yıl biçiminde yazın: 06.2027."),
            ],
            saved.Errors);
        Assert.False(saved.Saved);
        Assert.Empty((await finance.ExpensesAsync("2026-12")).Items);
    }

    [Fact]
    public async Task RowWithSeveralProblems_ListsAllOfThem_AndNoneItDoesNotHave()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);

        var report = await finance.PreviewAsync("expenses", ImportCalls.Expenses(
            ["01.12.26", "Uzay", "1.5", null, "Haftalık", "Haziran"],
            ["01.12.2026", "Uzay", "0", null, "Aylık", "11.2026"],
            // Without its date nobody can say that the last month is too early.
            ["01.12.26", "Kira", "100", null, "Aylık", "11.2026"],
            ["01.12.2026", "Kira", "100", new string('a', 501), null, "06.2027"]));

        Assert.Equal(
            [
                (2, "A"), (2, "B"), (2, "C"), (2, "E"), (2, "F"),
                (3, "B"), (3, "C"), (3, "F"),
                (4, "A"),
                (5, "D"), (5, "F"),
            ],
            report.Errors.Select(e => (e.Row, e.Column)));
    }

    [Fact]
    public async Task RowThatDiffersInOneValue_IsNew()
    {
        // What the import key holds (plan 0012, R-3): a value left out of it would lose the changed row in silence.
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        object?[] row = ["01.12.2026", "Kira", "100", "Ofis", "Aylık", "06.2027"];
        object?[] endless = ["01.12.2026", "Kira", "100", "Depo", "Aylık", null];
        object?[][] changed =
        [
            ["02.12.2026", "Kira", "100", "Ofis", "Aylık", "06.2027"],
            ["01.12.2026", "Pazarlama", "100", "Ofis", "Aylık", "06.2027"],
            ["01.12.2026", "Kira", "100,01", "Ofis", "Aylık", "06.2027"],
            ["01.12.2026", "Kira", "100", "Ofis 2", "Aylık", "06.2027"],
            ["01.12.2026", "Kira", "100", "Ofis", "Aylık", "07.2027"],
            ["01.12.2026", "Kira", "100", "Depo", "Yok", null], // the endless one, but once
        ];
        Assert.True((await finance.ImportAsync("expenses", ImportCalls.Expenses(row, endless))).Saved);

        Assert.Equal((0, 2, 0), (await finance.PreviewAsync("expenses", ImportCalls.Expenses(row, endless))).Counts);
        foreach (var other in changed)
        {
            // Each in a file of its own: beside the saved row it would count as its repeat, which is new anyway.
            Assert.Equal((string.Join('|', other), (1, 0, 0)), (string.Join('|', other), (await finance.PreviewAsync("expenses", ImportCalls.Expenses(other))).Counts));
        }
    }

    [Fact]
    public async Task SameRowsResaved_WithOneMore_AddsOnlyTheNewOne()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        object?[] coffee = ["10.12.2026", "Diğer", "250", "Kahve", null, null];
        await finance.ImportAsync("expenses", ImportCalls.Expenses(coffee, coffee));

        // The same values as Excel's own types and in another order; the third coffee is new.
        var more = await finance.ImportAsync("expenses", ImportCalls.Expenses(
            coffee, ["11.12.2026", "Kira", "100"], [new DateTime(2026, 12, 10), "DİĞER", 250, "Kahve", "Yok", null], coffee));
        // Deleted by hand, its row can come in again.
        var one = (await finance.ExpensesAsync("2026-12")).Items.First(e => e.Description == "Kahve");
        (await finance.DeleteExpenseAsync(one.Id, one.Version)).EnsureSuccessStatusCode();
        var back = await finance.ImportAsync("expenses", ImportCalls.Expenses(coffee, coffee, coffee));

        Assert.Equal((2, 2, 0), more.Counts);
        Assert.Equal([2, 4], more.SkippedRows);
        Assert.Equal((1, 2, 0), back.Counts);
        Assert.Equal(3, (await finance.ExpensesAsync("2026-12")).Items.Count(e => e.Description == "Kahve"));
    }

    [Fact]
    public async Task AmountShownInAnotherCurrency_IsAnError()
    {
        // B-50: "$1.000" was imported as ₺1.000, because the number itself is a bare 1000.
        (string Format, string? Shown)[] formats =
        [
            ("#,##0.00", null),
            ("General", null),
            ("₺#,##0.00", null),
            ("[$₺-41F]#,##0.00", null),
            ("[$TRY] #,##0.00", null),
            ("#,##0.00\\ \"TL\"", null),
            ("_-* #,##0.00\\ \"₺\"_-;-* #,##0.00\\ \"₺\"_-;_-* \"-\"??\\ \"₺\"_-;_-@_-", null),
            ("#,##0.00 \"KDV hariç\";[Red]-#,##0.00", null),
            ("[$-409]#,##0.00", null),
            // The language may be a tag with dashes of its own.
            ("[$₺-tr-TR]#,##0.00", null),
            ("[$-en-US]#,##0.00", null),
            ("_-[$₺-tr-TR]* #,##0.00_-;-[$₺-tr-TR]* #,##0.00_-;_-[$₺-tr-TR]* \"-\"??_-;_-@_-", null),
            ("[$TL.] #,##0.00", null),
            ("[$YTL-41F] #,##0.00", null),
            ("#,##0.00 [$Türk Lirası]", null),
            ("[$,-]#,##0.00", null),
            ("[$$-en-US]#,##0.00", "$"),
            ("[$€-x-euro2]#,##0.00", "€"),
            ("#,##0.00 [$kr-41D]", "kr"),
            ("#,##0.00 \"ABD Doları\"", "Doları"),
            ("#,##0.00 \"STERLİN\"", "STERLİN"),
            ("$#,##0.00", "$"),
            ("\"$\"#,##0.00", "$"),
            ("\\$#,##0.00", "$"),
            ("[$$-409]#,##0.00", "$"),
            ("#,##0.00\\ [$€-1]", "€"),
            ("_-[$£-809]* #,##0.00_-", "£"),
            ("[$USD] #,##0.00", "USD"),
            ("#,##0.00 \"USD\"", "USD"),
            ("#,##0.00\" euro\"", "euro"),
            ("#,##0.00;[Red]-$#,##0.00", "$"),
        ];
        using var workbook = new XLWorkbook();
        var data = workbook.AddWorksheet("Giderler");
        for (var i = 0; i < ImportCalls.ExpenseHeaders.Length; i++)
        {
            data.Cell(1, i + 1).SetValue(ImportCalls.ExpenseHeaders[i]);
        }

        for (var i = 0; i < formats.Length; i++)
        {
            data.Cell(i + 2, 1).SetValue("01.12.2026");
            data.Cell(i + 2, 2).SetValue("Kira");
            data.Cell(i + 2, 3).SetValue(1000 + i);
            data.Cell(i + 2, 3).Style.NumberFormat.Format = formats[i].Format;
        }

        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var report = await finance.ImportAsync("expenses", ImportCalls.Bytes(workbook));

        Assert.Equal(
            formats.Select((f, i) => (Row: i + 2, f.Shown)).Where(f => f.Shown is not null)
                .Select(f => (f.Row, "C", $"Hücre {f.Shown} biçiminde; yalnız TL tutar aktarılır. TL karşılığını yazıp hücrenin para birimini kaldırın.")),
            report.Errors.Select(e => (e.Row, e.Column, e.Message)));
        Assert.False(report.Saved);
    }

    [Fact]
    public async Task TurkishFormats_AndExcelTypes_ReadTheSameValue()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var file = ImportCalls.Expenses(
            ["31.12.2026", "Kira", "1.234,56", "a", "Aylık", "06.2027"],
            ["31/12/2026", "Kira", "1234,56", "b", "aylık", "6/2027"],
            ["2026-12-31", "Kira", "₺1.234,56", "c", "AYLIK", "2027-06"],
            [new DateTime(2026, 12, 31), "Kira", 1234.56, "d", "Aylık", new DateTime(2027, 6, 1)],
            ["31.12.2026", "Kira", "1.234,56 TL", "e", "Aylık", "06.2027"]);

        var preview = await finance.PreviewAsync("expenses", file);
        // A date typed as an amount and a bare number as a date are not guessed.
        var turned = await finance.PreviewAsync("expenses", ImportCalls.Expenses([46022, "Kira", new DateTime(2026, 5, 12)]));

        Assert.Equal(0, preview.ErrorCount);
        Assert.All(preview.Rows, r => Assert.Equal(("2026-12-31", "1234.56", "Aylık", "2027-06"), (r.Cells[0], r.Cells[2], r.Cells[4], r.Cells[5])));
        Assert.Equal(
            [("A", "46022"), ("C", "12.05.2026")],
            turned.Errors.Select(e => (e.Column, e.Value)));
        Assert.StartsWith("Excel bu hücreyi tarihe çevirmiş", turned.Errors[1].Message, StringComparison.Ordinal);
    }
}
