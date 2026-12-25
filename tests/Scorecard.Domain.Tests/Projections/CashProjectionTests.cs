using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Projections;

namespace Scorecard.Domain.Tests.Projections;

/// <summary>Spec 0008 R-5 (BR-15): the 12 months after the current one.</summary>
public sealed class CashProjectionTests
{
    private static readonly Period December = new(2026, 12);

    [Fact]
    public void HandComputedYear_MatchesEveryRow()
    {
        // The year of the design's S-8, worked out by hand: 78.000 a month from an open-ended job, an
        // instalment plan's last two lines, 80.000 a month of expenses, 4.500,50 until June, a fair in March.
        List<ExpectedIncome> waiting =
        [
            .. Enumerable.Range(0, 13).Select(i => new ExpectedIncome(December.AddMonths(i), new Money(78_000m), false)),
            new(new Period(2027, 1), new Money(43_333.33m), true),
            new(new Period(2027, 2), new Money(33_333.34m), true),
        ];
        Expense[] expenses =
        [
            Monthly(new DateOnly(2026, 1, 1), 62_000m),
            Monthly(new DateOnly(2026, 1, 31), 18_000m),
            Monthly(new DateOnly(2026, 6, 1), 4_500.50m, new Period(2027, 6)),
            OneTime(new DateOnly(2027, 3, 15), 15_000m),
            OneTime(new DateOnly(2026, 12, 23), 9_500m),
        ];

        var projection = CashProjection.Build(December, waiting, expenses);

        (string, decimal, decimal, decimal, decimal, decimal)[] expected =
        [
            ("2027-01", 121_333.33m, 84_500.50m, 0m, 36_832.83m, 36_832.83m),
            ("2027-02", 111_333.34m, 84_500.50m, 0m, 26_832.84m, 63_665.67m),
            ("2027-03", 78_000m, 99_500.50m, 15_000m, -21_500.50m, 42_165.17m),
            ("2027-04", 78_000m, 84_500.50m, 0m, -6_500.50m, 35_664.67m),
            ("2027-05", 78_000m, 84_500.50m, 0m, -6_500.50m, 29_164.17m),
            ("2027-06", 78_000m, 84_500.50m, 0m, -6_500.50m, 22_663.67m),
            ("2027-07", 78_000m, 80_000m, 0m, -2_000m, 20_663.67m),
            ("2027-08", 78_000m, 80_000m, 0m, -2_000m, 18_663.67m),
            ("2027-09", 78_000m, 80_000m, 0m, -2_000m, 16_663.67m),
            ("2027-10", 78_000m, 80_000m, 0m, -2_000m, 14_663.67m),
            ("2027-11", 78_000m, 80_000m, 0m, -2_000m, 12_663.67m),
            ("2027-12", 78_000m, 80_000m, 0m, -2_000m, 10_663.67m),
        ];
        Assert.Equal(expected, projection.Months.Select(m => (m.Period.ToString(), m.Income.Amount, m.Expense.Amount, m.OneTimeExpense.Amount, m.Net.Amount, m.CumulativeNet.Amount)));
        Assert.Equal((1_012_666.67m, 1_002_003m, 10_663.67m), (projection.TotalIncome.Amount, projection.TotalExpense.Amount, projection.TotalNet.Amount));
    }

    [Fact]
    public void StartsNextMonth_HasTwelveRows()
    {
        var projection = CashProjection.Build(December, [], []);

        Assert.Equal(Enumerable.Range(1, 12).Select(i => December.AddMonths(i)), projection.Months.Select(m => m.Period));
        Assert.All(projection.Months, m => Assert.Equal(Money.Zero, m.CumulativeNet));
        Assert.Equal(new BeyondProjection(Money.Zero, null, null), projection.Beyond);
        Assert.Equal((Money.Zero, 0), (projection.Overdue, projection.OverdueCount));
    }

    [Fact]
    public void OverdueAndCurrentMonth_StayOut()
    {
        ExpectedIncome[] waiting =
        [
            new(new Period(2026, 10), new Money(60_000m), true),
            new(new Period(2026, 11), new Money(5_999.50m), false),
            new(December, new Money(7_000m), true),
            new(new Period(2027, 1), new Money(100m), true),
        ];

        var projection = CashProjection.Build(December, waiting, []);

        Assert.Equal(new Money(100m), projection.TotalIncome);
        Assert.Equal((new Money(65_999.50m), 2), (projection.Overdue, projection.OverdueCount));
        Assert.Equal(Money.Zero, projection.Beyond.Amount);
    }

    [Fact]
    public void Beyond_SumsBoundedJobsOnly()
    {
        ExpectedIncome[] waiting =
        [
            new(new Period(2027, 12), new Money(1m), true),
            new(new Period(2028, 1), new Money(100_000m), true),
            new(new Period(2028, 5), new Money(90_000m), true),
            new(new Period(2028, 9), new Money(40_000m), false),
        ];

        var projection = CashProjection.Build(December, waiting, [Monthly(new DateOnly(2026, 1, 1), 5m)]);

        Assert.Equal(new BeyondProjection(new Money(190_000m), new Period(2028, 1), new Period(2028, 5)), projection.Beyond);
        Assert.Equal((new Money(1m), new Money(60m)), (projection.TotalIncome, projection.TotalExpense));
    }

    private static Expense Monthly(DateOnly date, decimal amount, Period? last = null) => Create(date, amount, ExpenseRecurrence.Monthly, last);

    private static Expense OneTime(DateOnly date, decimal amount) => Create(date, amount, ExpenseRecurrence.None, null);

    private static Expense Create(DateOnly date, decimal amount, ExpenseRecurrence recurrence, Period? last)
    {
        var (expense, error) = Expense.Create(Guid.NewGuid(), Guid.NewGuid(), new ExpenseTerms(date, Guid.NewGuid(), new Money(amount), null, recurrence, last), DateTimeOffset.UnixEpoch);
        Assert.Null(error);
        return expense!;
    }
}
