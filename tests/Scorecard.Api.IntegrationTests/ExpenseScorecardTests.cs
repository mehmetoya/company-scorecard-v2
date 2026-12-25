using Scorecard.Api.IntegrationTests.Infrastructure;

namespace Scorecard.Api.IntegrationTests;

/// <summary>Spec 0008 AC-4 (R-4): the scorecard's month expense, net and breakdown come from the expenses.</summary>
[Trait("Category", "Integration")]
public sealed class ExpenseScorecardTests : IAsyncLifetime
{
    private readonly ApiFactory api = new();

    public ValueTask InitializeAsync() => api.InitializeAsync();

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public async Task MonthExpenseNetAndBreakdown_AreComputed()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        await finance.NewMonthlyAsync("2026-01-01", "Personel", "62000");
        await finance.NewMonthlyAsync("2026-03-31", "Kira", "18000");
        await finance.NewMonthlyAsync("2026-06-01", "Yazılım", "4500.50", "2027-06");
        await finance.NewExpenseAsync("2026-12-10", "Pazarlama", "10000");
        await finance.NewExpenseAsync("2026-12-31", "Pazarlama", "2000");

        // Not in December: another month, a series that ended, one that has not begun.
        await finance.NewExpenseAsync("2026-11-30", "Kira", "999");
        await finance.NewMonthlyAsync("2026-01-01", "Kira", "999", "2026-11");
        await finance.NewMonthlyAsync("2027-01-01", "Kira", "999");

        var scorecard = await finance.ScorecardExpensesAsync();

        Assert.Equal(("2026-12", "96500.50"), (scorecard.Month, scorecard.MonthExpense));
        Assert.Equal(
            [new("Personel", "62000.00"), new("Kira", "18000.00"), new("Pazarlama", "12000.00"), new("Yazılım", "4500.50")],
            scorecard.ExpenseBreakdown);
        Assert.Equal((await finance.ExpensesAsync("2026-12")).MonthTotal, scorecard.MonthExpense);
    }

    [Fact]
    public async Task Net_MayBeNegative()
    {
        // No collection exists before spec 0006, so the month's income is 0 and the net is all expense.
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        await finance.NewExpenseAsync("2026-12-10", "Vergi ve SGK", "7000.25");

        var scorecard = await finance.ScorecardExpensesAsync();

        Assert.Equal(("0.00", "7000.25", "-7000.25"), (scorecard.MonthIncome, scorecard.MonthExpense, scorecard.MonthNet));
    }

    [Fact]
    public async Task MonthTurns_MonthlyCounts_OneTimeDoesNot()
    {
        var finance = await api.SignedInClientAsync(Seed.BoreasFinance);
        await finance.NewMonthlyAsync("2026-12-31", "Kira", "18000");
        await finance.NewExpenseAsync("2026-12-31", "Pazarlama", "12000");
        Assert.Equal("30000.00", (await finance.ScorecardExpensesAsync()).MonthExpense);

        api.MoveTo(new DateTime(2027, 2, 1, 0, 0, 0));
        finance = await api.SignedInClientAsync(Seed.BoreasFinance);

        var february = await finance.ScorecardExpensesAsync();
        Assert.Equal(("2027-02", "18000.00"), (february.Month, february.MonthExpense));
    }
}
