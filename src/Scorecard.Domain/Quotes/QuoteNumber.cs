using System.Globalization;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// <c>TKF-YYYY-NNN</c> (BR-11, spec 0003 R-1): the year of the opening instant in the organization's
/// time zone and a per-organization, per-year sequence from 1; past 999 it simply grows to four digits.
/// </summary>
public readonly record struct QuoteNumber
{
    public QuoteNumber(int year, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        Year = year;
        Sequence = sequence;
    }

    public int Year { get; }

    public int Sequence { get; }

    /// <summary>The numbering year of an instant: its calendar year in the organization's time zone.</summary>
    public static int YearOf(DateTimeOffset instant, TimeZoneInfo organizationTimeZone) =>
        TimeZoneInfo.ConvertTime(instant, organizationTimeZone).Year;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"TKF-{Year:D4}-{Sequence:D3}");
}
