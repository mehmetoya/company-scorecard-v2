using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.PublicQuotes;

/// <summary>Whether the customer can approve, and if not, why (R-4, R-5).</summary>
public enum PublicQuoteState
{
    Open = 1,

    /// <summary>The company is preparing a new revision.</summary>
    Updating = 2,

    /// <summary>The quote's validity date has passed.</summary>
    Expired = 3,

    /// <summary>The company closed the quote itself.</summary>
    Closed = 4,

    Approved = 5,
}

public sealed record PublicApproval(string Name, DateTimeOffset ApprovedAt);

/// <summary>
/// Everything the customer's page receives (R-2). Nothing internal belongs here: no ids, no
/// responsible user, no other or unsent revision.
/// </summary>
public sealed record PublicQuoteView(
    PublicQuoteState State, string Organization, string Number, string Title, int Revision, Money Amount, string? ScopeNote,
    DateOnly ValidUntil, DateTimeOffset LinkExpiresAt, PublicApproval? Approval)
{
    public static readonly AppError LinkInvalid = new(ErrorKind.NotFound, "link_invalid", "Bağlantı geçersiz ya da süresi dolmuş.");

    public static AppError LimitReached(int retryAfterSeconds) =>
        new(ErrorKind.RateLimited, "rate_limited", "Çok fazla istek. Biraz bekleyip tekrar deneyin.", RetryAfterSeconds: retryAfterSeconds);

    public static PublicQuoteView Of(string organization, Quote quote, QuoteApprovalLink link, QuoteApproval? approval, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(link);
        var shown = quote.LastSent ?? throw new InvalidOperationException("A linked quote has been sent.");
        return new PublicQuoteView(
            StateOf(quote, approval, today),
            organization,
            quote.Number,
            quote.Title,
            shown.Number,
            shown.Amount,
            shown.ScopeNote,
            shown.ValidUntil,
            link.ExpiresAt,
            approval is null ? null : new PublicApproval(approval.ApproverName, approval.ApprovedAt));
    }

    private static PublicQuoteState StateOf(Quote quote, QuoteApproval? approval, DateOnly today) => quote.Status switch
    {
        _ when approval is not null => PublicQuoteState.Approved,
        QuoteStatus.InRevision => PublicQuoteState.Updating,
        QuoteStatus.Sent => quote.IsExpired(today) ? PublicQuoteState.Expired : PublicQuoteState.Open,
        _ => PublicQuoteState.Closed,
    };
}
