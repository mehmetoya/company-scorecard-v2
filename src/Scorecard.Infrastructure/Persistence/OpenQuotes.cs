using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The one definition of the open pipeline in queries: Teklif Hattı and the scorecard both read it,
/// so their totals cannot differ (spec 0004 R-3).
/// </summary>
internal static class OpenQuotes
{
    public static readonly QuoteStatus[] Statuses = [QuoteStatus.Draft, QuoteStatus.Sent, QuoteStatus.InRevision];

    public static IQueryable<Quote> WhereOpen(this IQueryable<Quote> quotes) => quotes.Where(q => Statuses.Contains(q.Status));

    /// <summary>Each quote's current amount: its last revision's.</summary>
    public static IQueryable<Money> CurrentAmounts(this IQueryable<Quote> quotes) =>
        quotes.Select(q => q.Revisions.OrderByDescending(v => v.Number).Select(v => v.Amount).First());
}
