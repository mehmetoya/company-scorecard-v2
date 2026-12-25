using Microsoft.Extensions.Time.Testing;
using Scorecard.Domain.Common;

namespace Scorecard.Domain.Tests.Common;

public sealed class PeriodTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    [Fact]
    public void Current_UtcIsLastEveningOfMonth_UsesOrganizationTimeZone()
    {
        // 2026-12-31 22:30 UTC is already 2027-01-01 01:30 in Istanbul (UTC+3).
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));

        var period = Period.Current(clock, Istanbul);

        Assert.Equal(new Period(2027, 1), period);
    }

    [Fact]
    public void ToString_Always_IsYearDashTwoDigitMonth()
    {
        Assert.Equal("2026-03", new Period(2026, 3).ToString());
    }

    [Theory]
    [InlineData(2026, 11, 3, 2027, 2)]
    [InlineData(2026, 1, -1, 2025, 12)]
    public void AddMonths_CrossingYear_RollsYear(int year, int month, int add, int expectedYear, int expectedMonth)
    {
        Assert.Equal(new Period(expectedYear, expectedMonth), new Period(year, month).AddMonths(add));
    }

    [Fact]
    public void Constructor_MonthOutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Period(2026, 13));
    }

    [Theory]
    [InlineData(2026, 12, 1, "2026 Q4", 2026, 10)]
    [InlineData(2026, 1, 1, "2026 Q1", 2026, 1)]
    [InlineData(2026, 3, 4, "2025 Q4", 2026, 1)]
    [InlineData(2026, 4, 4, "2026 Q1", 2026, 4)]
    public void FiscalQuarter_Containing_UsesFiscalYearStart(int year, int month, int fyStart, string label, int firstYear, int firstMonth)
    {
        var quarter = FiscalQuarter.Containing(new Period(year, month), fyStart);

        Assert.Equal(label, quarter.ToString());
        Assert.Equal(new Period(firstYear, firstMonth), quarter.FirstMonth);
        Assert.True(quarter.Contains(new Period(year, month)));
    }

    [Fact]
    public void TryParse_YearDashMonth_RoundTrips()
    {
        Assert.True(Period.TryParse("2026-12", out var period));
        Assert.Equal(new Period(2026, 12), period);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("1999-12")]
    [InlineData("2026-1")]
    [InlineData("2026/12")]
    [InlineData("+026-12")]
    [InlineData("2026-12-01")]
    public void TryParse_AnythingElse_IsRefused(string? text)
    {
        Assert.False(Period.TryParse(text, out _));
    }

    [Fact]
    public void MonthsUntil_CrossingYear_Counts()
    {
        Assert.Equal(2, new Period(2026, 12).MonthsUntil(new Period(2027, 2)));
        Assert.Equal(-1, new Period(2027, 1).MonthsUntil(new Period(2026, 12)));
    }

    [Theory]
    [InlineData(2026, 11, "2026-11-30", 0)]
    [InlineData(2026, 11, "2026-12-01", 1)]
    [InlineData(2026, 11, "2026-12-25", 25)]
    [InlineData(2026, 10, "2026-12-25", 55)]
    [InlineData(2028, 2, "2028-03-01", 1)]
    [InlineData(2027, 1, "2026-12-25", 0)]
    public void DaysPast_CountsFromTheLastDayOfTheMonth(int year, int month, string today, int days)
    {
        Assert.Equal(days, new Period(year, month).DaysPast(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void FiscalQuarter_OfYear_GivesFourConsecutiveQuarters()
    {
        var quarters = FiscalQuarter.OfYear(2026, 4);

        Assert.Equal(["2026 Q1", "2026 Q2", "2026 Q3", "2026 Q4"], quarters.Select(q => q.ToString()));
        Assert.Equal([new Period(2026, 4), new Period(2026, 7), new Period(2026, 10), new Period(2027, 1)], quarters.Select(q => q.FirstMonth));
        Assert.Equal(new Period(2027, 3), quarters[^1].LastMonth);
    }
}
