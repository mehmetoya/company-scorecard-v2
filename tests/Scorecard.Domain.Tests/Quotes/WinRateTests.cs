using Scorecard.Domain.Quotes;

namespace Scorecard.Domain.Tests.Quotes;

/// <summary>Spec 0004 AC-1, AC-2: which closed quotes count, in which window, and how the percent is rounded.</summary>
public sealed class WinRateTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly DateTimeOffset Recently = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SentAt = new(2025, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ClosedQuote Won(DateTimeOffset? closedAt = null) => new(QuoteStatus.Won, null, SentAt, closedAt ?? Recently);

    private static ClosedQuote Lost(LossReason reason = LossReason.Price) => new(QuoteStatus.Lost, reason, SentAt, Recently);

    private static ClosedQuote Abandoned(bool sent) => new(QuoteStatus.Abandoned, null, sent ? SentAt : null, Recently);

    [Fact]
    public void Of_CountsWonLostAndSentAbandoned_NotUnsentDrafts()
    {
        var rate = WinRate.Of([Won(), Won(), Won(), Lost(), Abandoned(sent: true), Abandoned(sent: false)], Today, Istanbul);

        Assert.Equal((3, 1, 1, 5), (rate.Won, rate.Lost, rate.Abandoned, rate.Decided));
        Assert.Equal(60, rate.Percent);
    }

    [Fact]
    public void Of_ClosedTwelveMonthsAgoToday_IsOut_NextDayIsIn()
    {
        var dayOut = new DateTimeOffset(2025, 12, 20, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(0, WinRate.Of([Won(dayOut)], Today, Istanbul).Decided);
        Assert.Equal(1, WinRate.Of([Won(dayOut.AddDays(1))], Today, Istanbul).Decided);
        Assert.Equal(1, WinRate.Of([Won(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero))], Today, Istanbul).Decided);
    }

    [Fact]
    public void Of_ClosingDay_IsInOrganizationTimeZone()
    {
        // Istanbul's midnight is 21:00 UTC: 20:59 UTC is still 20 December there, 21:00 is the 21st.
        var lastMinute = new DateTimeOffset(2025, 12, 20, 20, 59, 0, TimeSpan.Zero);

        Assert.Equal(0, WinRate.Of([Won(lastMinute)], Today, Istanbul).Decided);
        Assert.Equal(1, WinRate.Of([Won(lastMinute.AddMinutes(1))], Today, Istanbul).Decided);
    }

    [Theory]
    [InlineData("Pacific/Kiritimati")]
    [InlineData("Europe/Istanbul")]
    [InlineData("Pacific/Pago_Pago")]
    public void EarliestClosing_IsBeforeTheFirstCountedDay_InEveryTimeZone(string timeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        var firstCountedMidnight = new DateTime(2025, 12, 21, 0, 0, 0, DateTimeKind.Unspecified);

        Assert.True(WinRate.EarliestClosing(Today) <= new DateTimeOffset(firstCountedMidnight, zone.GetUtcOffset(firstCountedMidnight)));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 100)]
    [InlineData(1, 2, 33)]
    [InlineData(2, 1, 67)]
    [InlineData(1, 7, 13)] // 12.5 → 13
    [InlineData(1, 199, 1)] // 0.5 → 1
    [InlineData(6, 5, 55)] // 54.54…
    public void Of_RoundsHalfUp(int won, int lost, int percent)
    {
        var rate = WinRate.Of([.. Enumerable.Repeat(Won(), won), .. Enumerable.Repeat(Lost(), lost)], Today, Istanbul);

        Assert.Equal(percent, rate.Percent);
    }

    [Fact]
    public void Of_NothingDecided_HasNoPercent()
    {
        Assert.Null(WinRate.Of([], Today, Istanbul).Percent);
        Assert.Null(WinRate.Of([Abandoned(sent: false)], Today, Istanbul).Percent);
    }

    [Fact]
    public void Of_CountsLossReasons_InFixedOrder()
    {
        var rate = WinRate.Of([Lost(LossReason.Timing), Lost(LossReason.Price), Lost(LossReason.Price), Lost(LossReason.Competitor), Won()], Today, Istanbul);

        Assert.Equal(
            [new(LossReason.Price, 2), new(LossReason.Competitor, 1), new(LossReason.Timing, 1), new(LossReason.Other, 0)],
            rate.LossReasons);
    }
}
