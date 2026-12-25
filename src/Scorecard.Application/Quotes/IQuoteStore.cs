using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

public enum StatusFilter
{
    All = 0,
    Open = 1,
    Closed = 2,
}

/// <summary>The pipeline's filters (R-5): status group, responsible user, and a Turkish-folded search term.</summary>
public sealed record QuoteFilter(StatusFilter Status, Guid? Responsible, string? Search);

/// <summary>One quote as stored, with its current (last) revision's amount and validity.</summary>
public sealed record QuoteListItem(
    Guid Id, string Number, int Revision, string Title, Guid CustomerId, string CustomerTitle, Guid ResponsibleUserId,
    Money Amount, DateOnly ValidUntil, QuoteStatus Status, LossReason? LossReason, DateTimeOffset CreatedAt, DateTimeOffset? FirstSentAt, uint Version);

/// <summary>The job a won quote opened (spec 0005, R-2).</summary>
public sealed record QuoteJob(Guid Id, string Number);

/// <summary>
/// Quotes of the caller's organization only (tenant filter). <c>visibleTo</c> narrows to one
/// responsible user (Sales, R-7); a quote outside it is "not found", exactly like a missing one.
/// </summary>
public interface IQuoteStore
{
    Task<IReadOnlyList<QuoteListItem>> ListAsync(Guid? visibleTo, QuoteFilter filter, CancellationToken cancellationToken);

    /// <summary>Current amounts of the open quotes the caller may see (R-5 header).</summary>
    Task<IReadOnlyList<Money>> OpenAmountsAsync(Guid? visibleTo, CancellationToken cancellationToken);

    /// <summary>The quotes the caller may see that closed at or after <paramref name="since"/> (spec 0004 R-1).</summary>
    Task<IReadOnlyList<ClosedQuote>> ClosedSinceAsync(Guid? visibleTo, DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ResponsibleIdsAsync(Guid? visibleTo, CancellationToken cancellationToken);

    /// <summary>Tracked with its revisions, for a change or a detail view.</summary>
    Task<Quote?> FindAsync(Guid id, Guid? visibleTo, CancellationToken cancellationToken);

    /// <summary>The customer's title, or null when the organization has no such customer.</summary>
    Task<string?> CustomerTitleAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>The job opened from the quote, if there is one.</summary>
    Task<QuoteJob?> JobOfAsync(Guid quoteId, CancellationToken cancellationToken);

    /// <summary>The quote's customer link in force, if there is one (spec 0009).</summary>
    Task<QuoteApprovalLink?> ActiveLinkAsync(Guid quoteId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The links in force that this user made, open quotes only, in the order of the quotes' numbers (B-45).</summary>
    Task<IReadOnlyList<UserApprovalLink>> ActiveLinksOfAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Ends the quote's link and saves the new one with its event; false when a parallel request made one first.</summary>
    Task<bool> ReplaceLinkAsync(QuoteApprovalLink link, EventLogEntry entry, CancellationToken cancellationToken);

    /// <summary>Ends the link in force, or only <paramref name="linkId"/>, and saves the event; without such a link nothing is written.</summary>
    Task RevokeLinkAsync(Guid quoteId, Guid? linkId, EventLogEntry entry, CancellationToken cancellationToken);

    void Add(Quote quote);

    void Add(EventLogEntry entry);

    /// <summary>
    /// Saves the quote's changes and the new events in one transaction, rewriting the quote row
    /// with <paramref name="expectedVersion"/> as its version check. False when someone else
    /// changed the quote in the meantime (R-11): then nothing is written.
    /// </summary>
    Task<bool> SaveAsync(Quote quote, uint? expectedVersion, CancellationToken cancellationToken);
}

/// <summary>Users of the caller's organization: by id, or the ones a quote may be handed to (docs/architecture.md, rule 4).</summary>
public interface IQuoteUsers
{
    Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>The user's role in the caller's organization; null when the user is not in it.</summary>
    Task<Role?> RoleOfAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The caller's organization's Owner and Sales users (spec 0004 R-4), in no order.</summary>
    Task<IReadOnlyList<Assignee>> AssignableAsync(CancellationToken cancellationToken);
}
