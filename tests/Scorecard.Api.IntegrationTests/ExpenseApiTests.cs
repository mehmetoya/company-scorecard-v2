using System.Net;
using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-1, AC-2: adding, editing and deleting expenses, and the months a series counts in.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseApiTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task AddEditDelete_ChangesListAndTotal()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var rent = await finance.NewExpenseAsync("2026-12-01", "Kira", "18000", "  Ofis kirası ");
        var fair = await finance.NewExpenseAsync("2026-12-10", "Pazarlama", "12000.50");
        Assert.Equal(("Ofis kirası", "18000.00", "None", null), (rent.Description, rent.Amount, rent.Recurrence, rent.LastMonth));

        var list = await finance.ExpensesAsync("2026-12");
        Assert.Equal(("2026-12", "30000.50", "30000.50"), (list.Month, list.MonthTotal, list.ListTotal));
        Assert.Equal([fair.Id, rent.Id], list.Items.Select(i => i.Id));
        Assert.Equal(new DateOnly(2026, 12, 10), list.Items[0].OccursOn);

        var filtered = await finance.ExpensesAsync("2026-12", rent.CategoryId);
        Assert.Equal(("30000.50", "18000.00", rent.Id), (filtered.MonthTotal, filtered.ListTotal, Assert.Single(filtered.Items).Id));

        var edited = await (await finance.PutExpenseAsync(rent.Id, rent.Version, rent.Form() with { Amount = "19500", Description = null })).ReadExpenseAsync();
        Assert.Equal(("19500.00", null), (edited.Amount, edited.Description));
        Assert.Equal(edited, await finance.ExpenseAsync(rent.Id));
        Assert.Equal("31500.50", (await finance.ExpensesAsync("2026-12")).MonthTotal);

        Assert.Equal(HttpStatusCode.OK, (await finance.DeleteExpenseAsync(rent.Id, edited.Version)).StatusCode);
        Assert.Equal([fair.Id], (await finance.ExpensesAsync("2026-12")).Items.Select(i => i.Id));
        Assert.Equal(HttpStatusCode.NotFound, (await finance.PutExpenseAsync(rent.Id, edited.Version, rent.Form())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await finance.DeleteExpenseAsync(rent.Id, edited.Version)).StatusCode);
    }

    [Fact]
    public async Task List_TellsTheMonthsOfTheFirstAndLastExpense()
    {
        // The other organization's own dates must not show here, nor ours there.
        var kuzey = await api.SignedInClientAsync(Seed.KuzeyFinance);
        var boreas = await api.SignedInClientAsync(Seed.BoreasFinance);
        var none = await kuzey.ExpensesAsync("2026-12");
        Assert.Equal((null, null), (none.FirstMonth, none.LastMonth));

        await kuzey.NewExpenseAsync("2019-03-31", "Kira", "100");
        await kuzey.NewMonthlyAsync("2021-05-10", "Kira", "100");
        var once = await kuzey.ExpensesAsync("2026-12");
        Assert.Equal(("2019-03", "2021-05"), (once.FirstMonth, once.LastMonth));

        await kuzey.NewMonthlyAsync("2020-01-10", "Kira", "100", "2031-07");
        await boreas.NewExpenseAsync("2001-01-01", "Kira", "100");
        var filtered = await kuzey.ExpensesAsync("2026-12", await kuzey.CategoryIdAsync("Pazarlama"));
        Assert.Equal(("2019-03", "2031-07"), (filtered.FirstMonth, filtered.LastMonth));
    }

    [Fact]
    public async Task Create_InvalidField_IsRefusedByField()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var saved = await finance.NewExpenseAsync("2026-12-01", "Kira", "18000");
        var valid = saved.Form();
        (ExpenseForm Form, string Field, string Message)[] cases =
        [
            (valid with { Amount = "0" }, "amount", "Tutar 0'dan büyük olmalı."),
            (valid with { Amount = "-5" }, "amount", "Tutar 0'dan büyük olmalı."),
            (valid with { Amount = "10.505" }, "amount", "Tutarda en çok iki kuruş hanesi olabilir."),
            (valid with { Amount = null }, "amount", "Tutar girin."),
            (valid with { CategoryId = null }, "categoryId", "Kategori seçin."),
            (valid with { Description = new string('a', 501) }, "description", "Açıklama en çok 500 karakter olabilir."),
            (valid with { Date = null }, "date", "Tarih girin."),
            (valid with { Date = new DateOnly(1999, 12, 31) }, "date", "Tarih 2000 ile 2099 arasında olmalı."),
            (valid with { Recurrence = null }, "recurrence", "Tekrar seçin."),
            (valid with { Recurrence = "Monthly", LastMonth = "2026-11" }, "lastMonth", "Son ay başlangıç ayından önce olamaz."),
            (valid with { Recurrence = "Monthly", LastMonth = "Mart" }, "lastMonth", "Son ay geçersiz."),
            (valid with { LastMonth = "2027-03" }, "lastMonth", "Son ay yalnız aylık giderde seçilir."),
        ];

        foreach (var (form, field, message) in cases)
        {
            foreach (var response in new[] { await finance.PostExpenseAsync(form), await finance.PutExpenseAsync(saved.Id, saved.Version, form) })
            {
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                var error = Assert.Single(await response.FieldErrorsAsync());
                Assert.Equal((field, message), (error.Key, Assert.Single(error.Value)));
            }
        }

        // Every wrong field is told at once (S-3).
        var both = await finance.PostExpenseAsync(valid with { Amount = "0", CategoryId = null });
        Assert.Equal(["amount", "categoryId"], (await both.FieldErrorsAsync()).Keys.Order(StringComparer.Ordinal));

        Assert.Equal([saved.Id], (await finance.ExpensesAsync("2026-12")).Items.Select(i => i.Id));
        Assert.Equal(saved, await finance.ExpenseAsync(saved.Id));
        await (await finance.PostExpenseAsync(valid with { Amount = "0.01", Description = new string('a', 500) })).ReadExpenseAsync();
    }

    [Fact]
    public async Task FutureDate_IsAccepted()
    {
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        var fair = await owner.NewExpenseAsync("2027-03-15", "Pazarlama", "15000");

        Assert.Equal([fair.Id], (await owner.ExpensesAsync("2027-03")).Items.Select(i => i.Id));
        Assert.Empty((await owner.ExpensesAsync("2026-12")).Items);
    }

    [Fact]
    public async Task List_WithoutMonth_IsTheOrganizationsCurrentMonth_InvalidMonthRefused()
    {
        api.MoveTo(new DateTime(2027, 1, 1, 0, 30, 0));
        var owner = await api.SignedInClientAsync(Seed.BoreasOwner);

        Assert.Equal("2027-01", (await owner.ExpensesAsync("")).Month);
        var invalid = await owner.GetAsync("/api/expenses?month=2026-13", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("month", Assert.Single(await invalid.FieldErrorsAsync()).Key);
    }

    [Fact]
    public async Task MonthlySeries_ListedJanuaryToMarch_NotApril()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var cloud = await finance.NewMonthlyAsync("2027-01-31", "Yazılım", "4500.50", "2027-03");

        var days = new List<DateOnly?>();
        foreach (var month in new[] { "2026-12", "2027-01", "2027-02", "2027-03", "2027-04" })
        {
            var list = await finance.ExpensesAsync(month);
            Assert.Equal(list.Items.Count == 0 ? "0.00" : "4500.50", list.MonthTotal);
            days.Add(list.Items.SingleOrDefault()?.OccursOn);
        }

        Assert.Equal([null, new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31), null], days);
        Assert.Equal(("Monthly", "2027-03"), (cloud.Recurrence, cloud.LastMonth));
    }

    [Fact]
    public async Task EditSeries_ChangesEveryMonth()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        var rent = await finance.NewMonthlyAsync("2026-01-01", "Kira", "18000");

        await (await finance.PutExpenseAsync(rent.Id, rent.Version, rent.Form() with { Amount = "19500", LastMonth = "2026-12" })).ReadExpenseAsync();

        Assert.Equal("19500.00", (await finance.ExpensesAsync("2026-01")).MonthTotal);
        Assert.Equal("19500.00", (await finance.ExpensesAsync("2026-12")).MonthTotal);
        Assert.Equal("0.00", (await finance.ExpensesAsync("2027-01")).MonthTotal);
    }
}
