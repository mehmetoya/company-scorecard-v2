namespace Scorecard.Domain.Common;

/// <summary>A calendar month (YYYY-MM), the unit of targets, revenue lines and expenses.</summary>
public readonly record struct Period : IComparable<Period>
{
    public Period(int year, int month)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 2000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9999);
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        Year = year;
        Month = month;
    }

    public int Year { get; }

    public int Month { get; }

    /// <summary>The month that contains "now" in the organization's time zone (never the server's).</summary>
    public static Period Current(TimeProvider clock, TimeZoneInfo organizationTimeZone)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var local = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), organizationTimeZone);
        return new Period(local.Year, local.Month);
    }

    /// <summary>"2026-12" and nothing else: four digits, a dash, a two-digit month of the year 2000 or later.</summary>
    public static bool TryParse(string? text, out Period period)
    {
        period = default;
        if (text is not { Length: 7 } || text[4] != '-'
            || !int.TryParse(text.AsSpan(0, 4), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var year)
            || !int.TryParse(text.AsSpan(5, 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var month)
            || year < 2000 || month is < 1 or > 12)
        {
            return false;
        }

        period = new Period(year, month);
        return true;
    }

    public Period AddMonths(int months)
    {
        var index = (Year * 12) + (Month - 1) + months;
        return new Period(index / 12, (index % 12) + 1);
    }

    /// <summary>Whole months from this month to the other: 0 for the same month, negative when it is earlier.</summary>
    public int MonthsUntil(Period other) => ((other.Year * 12) + other.Month) - ((Year * 12) + Month);

    public DateOnly LastDay => new(Year, Month, DateTime.DaysInMonth(Year, Month));

    /// <summary>BR-5: the days from the month's last day to today; 0 while the month has not passed.</summary>
    public int DaysPast(DateOnly today) => Math.Max(0, today.DayNumber - LastDay.DayNumber);

    public int CompareTo(Period other) => ((Year * 12) + Month).CompareTo((other.Year * 12) + other.Month);

    public override string ToString() => $"{Year:D4}-{Month:D2}";

    public static bool operator <(Period left, Period right) => left.CompareTo(right) < 0;

    public static bool operator >(Period left, Period right) => left.CompareTo(right) > 0;

    public static bool operator <=(Period left, Period right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Period left, Period right) => left.CompareTo(right) >= 0;
}
