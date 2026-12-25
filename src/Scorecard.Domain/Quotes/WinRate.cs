namespace Scorecard.Domain.Quotes;

/// <summary>What the win rate needs to know about a closed quote.</summary>
public sealed record ClosedQuote(QuoteStatus Status, LossReason? LossReason, DateTimeOffset? FirstSentAt, DateTimeOffset ClosedAt);

public sealed record LossReasonCount(LossReason Reason, int Count);

/// <summary>
/// Spec 0004 R-1, R-2: won / decided over the last 12 months. Decided means the customer had the
/// quote in hand: won, lost, or abandoned after it was sent. A draft abandoned before it was ever
/// sent holds no decision and is left out. <see cref="Percent"/> is null when nothing was decided.
/// </summary>
public sealed record WinRate(int Won, int Lost, int Abandoned, IReadOnlyList<LossReasonCount> LossReasons)
{
    private const int WindowMonths = 12;

    public int Decided => Won + Lost + Abandoned;

    /// <summary>Whole percent, half rounded up; integer arithmetic, no floating point.</summary>
    public int? Percent => Decided == 0 ? null : ((Won * 200) + Decided) / (2 * Decided);

    /// <summary>
    /// An instant no counted quote closed before, for the store's coarse filter. A day of slack
    /// covers every time zone; <see cref="Of"/> decides by the organization's calendar day.
    /// </summary>
    public static DateTimeOffset EarliestClosing(DateOnly today) =>
        new(today.AddMonths(-WindowMonths).AddDays(-1), TimeOnly.MinValue, TimeSpan.Zero);

    /// <summary>
    /// The quotes whose closing day, in the organization's time zone, is after the day 12 months
    /// before today. Loss reasons come in a fixed order, those with no loss as zero.
    /// </summary>
    public static WinRate Of(IEnumerable<ClosedQuote> closed, DateOnly today, TimeZoneInfo organizationTimeZone)
    {
        ArgumentNullException.ThrowIfNull(closed);
        var after = today.AddMonths(-WindowMonths);
        var decided = closed
            .Where(q => q.Status is QuoteStatus.Won or QuoteStatus.Lost || (q.Status == QuoteStatus.Abandoned && q.FirstSentAt is not null))
            .Where(q => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(q.ClosedAt, organizationTimeZone).DateTime) > after)
            .ToList();

        return new WinRate(
            decided.Count(q => q.Status == QuoteStatus.Won),
            decided.Count(q => q.Status == QuoteStatus.Lost),
            decided.Count(q => q.Status == QuoteStatus.Abandoned),
            [.. Enum.GetValues<LossReason>().Select(r => new LossReasonCount(r, decided.Count(q => q.Status == QuoteStatus.Lost && q.LossReason == r)))]);
    }
}
