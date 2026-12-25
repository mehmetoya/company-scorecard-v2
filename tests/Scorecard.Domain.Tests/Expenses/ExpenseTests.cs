using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;

namespace Scorecard.Domain.Tests.Expenses;

/// <summary>Spec 0008 R-1, R-2: an expense's rules and the months it counts in.</summary>
public sealed class ExpenseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Category = Guid.NewGuid();

    [Fact]
    public void Create_RejectsZeroNegativeAndLongDescription()
    {
        var valid = OneTime(new DateOnly(2026, 12, 10));

        Assert.Null(Expense.Check(valid));
        Assert.Null(Expense.Check(valid with { Amount = new Money(0.01m), Description = new string('a', 500) }));
        Assert.Equal("amount", Expense.Check(valid with { Amount = Money.Zero })?.Field);
        Assert.Equal("amount", Expense.Check(valid with { Amount = new Money(-1m) })?.Field);
        Assert.Equal("description", Expense.Check(valid with { Description = new string('a', 501) })?.Field);
        Assert.Equal("categoryId", Expense.Check(valid with { CategoryId = Guid.Empty })?.Field);
        Assert.Equal("date", Expense.Check(valid with { Date = new DateOnly(1999, 12, 31) })?.Field);
        Assert.Equal("date", Expense.Check(valid with { Date = new DateOnly(2100, 1, 1) })?.Field);

        var (expense, error) = Expense.Create(Guid.NewGuid(), Guid.NewGuid(), valid with { Amount = Money.Zero }, Now);
        Assert.Null(expense);
        Assert.Equal("amount_not_positive", error?.Code);
    }

    [Fact]
    public void Monthly_CountsOncePerMonth_UntilLastMonth()
    {
        var series = Create(Monthly(new DateOnly(2027, 1, 5), new Period(2027, 3)));

        Assert.Equal(
            [null, new DateOnly(2027, 1, 5), new DateOnly(2027, 2, 5), new DateOnly(2027, 3, 5), null],
            Days(series, new Period(2026, 12), 5));

        var endless = Create(Monthly(new DateOnly(2027, 1, 5), null));
        Assert.Null(endless.OccursOn(new Period(2026, 12)));
        Assert.Equal(new DateOnly(2060, 6, 5), endless.OccursOn(new Period(2060, 6)));
    }

    [Fact]
    public void StartedOn31st_CountsInFebruary_OnItsLastDay()
    {
        var series = Create(Monthly(new DateOnly(2027, 1, 31), null));

        Assert.Equal([new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 30)], Days(series, new Period(2027, 1), 4));
        Assert.Equal(new DateOnly(2028, 2, 29), series.OccursOn(new Period(2028, 2)));
    }

    [Fact]
    public void LastMonthBeforeStart_Rejected()
    {
        var start = new DateOnly(2027, 1, 31);

        Assert.Equal(("last_month_before_first", "lastMonth"), Broken(Monthly(start, new Period(2026, 12))));
        Assert.Null(Expense.Check(Monthly(start, new Period(2027, 1))));
        Assert.Equal(("last_month_out_of_range", "lastMonth"), Broken(Monthly(start, new Period(2100, 1))));
        Assert.Equal(("last_month_not_monthly", "lastMonth"), Broken(OneTime(start) with { LastMonth = new Period(2027, 3) }));
    }

    [Fact]
    public void OneTime_CountsInItsMonthOnly()
    {
        var expense = Create(OneTime(new DateOnly(2027, 3, 15)));

        Assert.Equal([null, new DateOnly(2027, 3, 15), null], Days(expense, new Period(2027, 2), 3));
    }

    [Fact]
    public void Edit_ReplacesEveryValue_InvalidEditChangesNothing()
    {
        var expense = Create(Monthly(new DateOnly(2027, 1, 5), null) with { Description = "  Ofis kirası " });
        Assert.Equal("Ofis kirası", expense.Description);

        Assert.NotNull(expense.Edit(OneTime(new DateOnly(2027, 2, 1)) with { Amount = Money.Zero }, Now));
        Assert.Equal((new DateOnly(2027, 1, 5), true), (expense.Date, expense.IsMonthly));

        Assert.Null(expense.Edit(OneTime(new DateOnly(2027, 2, 1)) with { Description = " " }, Now.AddDays(1)));
        Assert.Equal((new DateOnly(2027, 2, 1), false, null, Now, Now.AddDays(1)), (expense.Date, expense.IsMonthly, expense.Description, expense.CreatedAt, expense.UpdatedAt));
    }

    private static ExpenseTerms OneTime(DateOnly date) => new(date, Category, new Money(100m), null, ExpenseRecurrence.None, null);

    private static ExpenseTerms Monthly(DateOnly date, Period? last) => new(date, Category, new Money(100m), null, ExpenseRecurrence.Monthly, last);

    private static Expense Create(ExpenseTerms terms)
    {
        var (expense, error) = Expense.Create(Guid.NewGuid(), Guid.NewGuid(), terms, Now);
        Assert.Null(error);
        return expense!;
    }

    private static (string?, string?) Broken(ExpenseTerms terms)
    {
        var error = Expense.Check(terms);
        return (error?.Code, error?.Field);
    }

    private static DateOnly?[] Days(Expense expense, Period from, int months) => [.. Enumerable.Range(0, months).Select(i => expense.OccursOn(from.AddMonths(i)))];
}
