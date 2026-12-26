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
