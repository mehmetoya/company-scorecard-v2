namespace Scorecard.Domain.Common;

/// <summary>
/// A quarter of the organization's fiscal year. Fiscal year N starts in <c>fiscalYearStartMonth</c>
/// of calendar year N; quarter totals are the sum of their three months (BR-7).
/// </summary>
public readonly record struct FiscalQuarter(int FiscalYear, int Quarter, Period FirstMonth)
{
    public Period LastMonth => FirstMonth.AddMonths(2);

    public static FiscalQuarter Containing(Period period, int fiscalYearStartMonth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fiscalYearStartMonth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fiscalYearStartMonth, 12);
        var offset = ((period.Month - fiscalYearStartMonth) + 12) % 12;
        var fiscalYear = period.Month >= fiscalYearStartMonth ? period.Year : period.Year - 1;
        var quarter = (offset / 3) + 1;
        var first = new Period(fiscalYear, fiscalYearStartMonth).AddMonths((quarter - 1) * 3);
        return new FiscalQuarter(fiscalYear, quarter, first);
    }

    /// <summary>The four quarters of fiscal year <paramref name="fiscalYear"/>, in order.</summary>
    public static IReadOnlyList<FiscalQuarter> OfYear(int fiscalYear, int fiscalYearStartMonth) =>
        [.. Enumerable.Range(0, 4).Select(q => Containing(new Period(fiscalYear, fiscalYearStartMonth).AddMonths(q * 3), fiscalYearStartMonth))];

    public bool Contains(Period period) => period >= FirstMonth && period <= LastMonth;

    public override string ToString() => $"{FiscalYear} Q{Quarter}";
}
