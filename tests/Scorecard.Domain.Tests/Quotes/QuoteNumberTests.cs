using Scorecard.Domain.Quotes;

namespace Scorecard.Domain.Tests.Quotes;

public sealed class QuoteNumberTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    [Theory]
    [InlineData(1, "TKF-2026-001")]
    [InlineData(42, "TKF-2026-042")]
    [InlineData(999, "TKF-2026-999")]
    [InlineData(1000, "TKF-2026-1000")]
    public void ToString_PadsToThreeDigits_ThenGrows(int sequence, string expected)
    {
        Assert.Equal(expected, new QuoteNumber(2026, sequence).ToString());
    }

    [Fact]
    public void YearOf_LastMinuteOfYear_InTenantTimeZone_IsThatYear()
    {
        // 31.12.2026 23:59 in Istanbul is 20:59 UTC.
        Assert.Equal(2026, QuoteNumber.YearOf(new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero), Istanbul));
    }

    [Fact]
    public void YearOf_MidnightNewYear_InTenantTimeZone_IsNextYear()
    {
        // 01.01.2027 00:00 in Istanbul is still 2026 in UTC (21:00).
        Assert.Equal(2027, QuoteNumber.YearOf(new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero), Istanbul));
    }

    [Fact]
    public void Constructor_SequenceZero_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new QuoteNumber(2026, 0));
    }
}
