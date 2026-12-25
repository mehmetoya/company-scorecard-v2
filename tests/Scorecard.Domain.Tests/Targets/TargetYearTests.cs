using Scorecard.Domain.Common;
using Scorecard.Domain.Targets;

namespace Scorecard.Domain.Tests.Targets;

/// <summary>BR-7, spec 0007 R-1…R-4: totals come from the months; only real changes are reported.</summary>
public sealed class TargetYearTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

    private static readonly Money?[] NoQuarters = [null, null, null, null];

    private static TargetYear Year(int startMonth = 1) => new(Guid.NewGuid(), 2026, startMonth, Now);

    /// <summary>Twelve amounts in fiscal order; missing ones are "no target".</summary>
    private static Money?[] Months(params decimal?[] amounts) =>
        [.. Enumerable.Range(0, 12).Select(i => i < amounts.Length && amounts[i] is { } a ? new Money(a) : (Money?)null)];

    private static Money?[] Quarter(int quarter, decimal amount)
    {
        var quarters = new Money?[4];
        quarters[quarter - 1] = new Money(amount);
        return quarters;
    }

    [Fact]
    public void Totals_AreTheSumOfTheMonths()
    {
        var year = Year();

        year.Set(Months(100m, 100m, 120m, null, 50m, null, null, null, null, 0m), NoQuarters, Now);

        Assert.Equal(new Money(320m), year.QuarterTotal(1));
        Assert.Equal(new Money(50m), year.QuarterTotal(2));
        Assert.Null(year.QuarterTotal(3));
        Assert.Equal(Money.Zero, year.QuarterTotal(4));
        Assert.Equal(new Money(370m), year.Total);
        Assert.Null(Year().Total);
    }

    [Fact]
    public void FiscalYearFromApril_FirstQuarterIsAprilToJune()
    {
        var year = Year(startMonth: 4);

        year.Set(Months(1m, 2m, 4m, 8m, 16m, 32m, 64m, 128m, 256m, 512m, 1024m, 2048m), NoQuarters, Now);

        Assert.Equal(["2026-04", "2026-05", "2026-06"], year.Months.Take(3).Select(m => m.Period.ToString()));
        Assert.Equal("2027-03", year.Months[^1].Period.ToString());
        Assert.Equal(new Money(7m), year.QuarterTotal(1));
        Assert.Equal(new Money(3584m), year.QuarterTotal(4));
        Assert.Equal(new Money(4095m), year.Total);
    }

    [Theory]
    [InlineData(321, 1)]
    [InlineData(319, -1)]
    [InlineData(320, null)]
    public void ManualQuarter_OneLiraOff_HasDifference_EqualHasNone(int manual, int? difference)
    {
        var year = Year();

        year.Set(Months(100m, 100m, 120m), Quarter(1, manual), Now);

        Assert.Equal(difference is { } d ? new Money(d) : null, year.QuarterDifference(1));
        Assert.Equal(new Money(320m), year.QuarterTotal(1));
        Assert.Null(year.QuarterDifference(2));
    }

    [Fact]
    public void ManualQuarter_WithoutMonths_DiffersFromZero()
    {
        var year = Year();

        year.Set(Months(), Quarter(3, 500m), Now);

        Assert.Equal(new Money(500m), year.QuarterDifference(3));
        Assert.Null(year.QuarterTotal(3));
    }

    [Fact]
    public void Set_ReportsOnlyChangedCells_ZeroAndEmptyDiffer()
    {
        var year = Year();
        year.Set(Months(100m, 0m, null, 40m), Quarter(1, 100m), Now);

        var changes = year.Set(Months(120m, null, 0m, 40m), Quarter(1, 100m), Now.AddDays(1));

        Assert.Equal(
            [
                new TargetChange(year.Months[0].Id, new Money(100m), new Money(120m)),
                new TargetChange(year.Months[1].Id, Money.Zero, null),
                new TargetChange(year.Months[2].Id, null, Money.Zero),
            ],
            changes);
        Assert.Equal(Now.AddDays(1), year.UpdatedAt);
        Assert.Empty(year.Set(Months(120m, null, 0m, 40m), Quarter(1, 100m), Now.AddDays(2)));
        Assert.Equal(Now.AddDays(1), year.UpdatedAt);
    }

    [Fact]
    public void Set_NegativeOrMissingValues_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Year().Set(Months(-1m), NoQuarters, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => Year().Set([null], NoQuarters, Now));
    }
}
