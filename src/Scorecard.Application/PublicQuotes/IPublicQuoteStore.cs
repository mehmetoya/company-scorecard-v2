using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.PublicQuotes;

/// <summary>
/// What a customer's link opens. <see cref="FindLinkAsync"/> comes first: a valid key also sets the
/// tenant of the request, and the other members see that tenant's data only.
/// </summary>
public interface IPublicQuoteStore
{
    /// <summary>The link of the key, or null when it is unknown, expired or revoked.</summary>
    Task<QuoteApprovalLink?> FindLinkAsync(QuoteLinkKey key, DateTimeOffset now, CancellationToken cancellationToken);

    Task<Quote> QuoteAsync(Guid quoteId, CancellationToken cancellationToken);

    Task<QuoteApproval?> ApprovalAsync(Guid quoteId, CancellationToken cancellationToken);

    void Add(QuoteApproval approval);

    void Add(EventLogEntry entry);

    /// <summary>
    /// Saves everything added and changed in one transaction. False when the quote or the link changed
    /// in the meantime, or someone else approved first: then nothing is written.
    /// </summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}
