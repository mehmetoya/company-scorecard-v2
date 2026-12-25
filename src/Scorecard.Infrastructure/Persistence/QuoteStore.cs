using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Quotes through the tenant filter only. Search folds the term with the same Turkish rules the
/// stored keys were folded with and matches with an escaped LIKE (plan 0003, R-3).
/// </summary>
internal sealed class QuoteStore(ScorecardDbContext db) : IQuoteStore
{
    public async Task<IReadOnlyList<QuoteListItem>> ListAsync(Guid? visibleTo, QuoteFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var quotes = Visible(visibleTo);
        quotes = filter.Status switch
        {
            StatusFilter.Open => quotes.WhereOpen(),
            StatusFilter.Closed => quotes.Where(q => !OpenQuotes.Statuses.Contains(q.Status)),
            _ => quotes,
        };
        if (filter.Responsible is { } responsible)
        {
            quotes = quotes.Where(q => q.ResponsibleUserId == responsible);
        }

        var rows = from q in quotes
                   join c in db.Customers on q.CustomerId equals c.Id
                   select new { Quote = q, Customer = c };
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = TurkishText.ContainsPattern(filter.Search);
            rows = rows.Where(r => EF.Functions.Like(r.Quote.SearchText, pattern, @"\") || EF.Functions.Like(r.Customer.TitleKey, pattern, @"\"));
        }

        var list = await rows
            .OrderByDescending(r => r.Quote.Year)
            .ThenByDescending(r => r.Quote.Sequence)
            .Select(r => new
            {
                r.Quote.Id,
                r.Quote.Number,
                r.Quote.Title,
                r.Quote.CustomerId,
                CustomerTitle = r.Customer.Title,
                r.Quote.ResponsibleUserId,
                Current = r.Quote.Revisions.OrderByDescending(v => v.Number).Select(v => new { v.Number, v.Amount, v.ValidUntil }).First(),
                r.Quote.Status,
                r.Quote.LossReason,
                r.Quote.CreatedAt,
                r.Quote.FirstSentAt,
                r.Quote.Version,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. list.Select(r => new QuoteListItem(
            r.Id, r.Number, r.Current.Number, r.Title, r.CustomerId, r.CustomerTitle, r.ResponsibleUserId,
            r.Current.Amount, r.Current.ValidUntil, r.Status, r.LossReason, r.CreatedAt, r.FirstSentAt, r.Version))];
    }

    public async Task<IReadOnlyList<Money>> OpenAmountsAsync(Guid? visibleTo, CancellationToken cancellationToken) =>
        await Visible(visibleTo).WhereOpen().CurrentAmounts().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ClosedQuote>> ClosedSinceAsync(Guid? visibleTo, DateTimeOffset since, CancellationToken cancellationToken) =>
        await Visible(visibleTo)
            .Where(q => q.ClosedAt >= since)
            .Select(q => new ClosedQuote(q.Status, q.LossReason, q.FirstSentAt, q.ClosedAt!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ResponsibleIdsAsync(Guid? visibleTo, CancellationToken cancellationToken) =>
        await Visible(visibleTo).Select(q => q.ResponsibleUserId).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<Quote?> FindAsync(Guid id, Guid? visibleTo, CancellationToken cancellationToken) =>
        db.Quotes.Include(q => q.Revisions)
            .Where(q => q.Id == id && (visibleTo == null || q.ResponsibleUserId == visibleTo))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<string?> CustomerTitleAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.Where(c => c.Id == customerId).Select(c => c.Title).FirstOrDefaultAsync(cancellationToken);

    public Task<QuoteJob?> JobOfAsync(Guid quoteId, CancellationToken cancellationToken) =>
        db.Jobs.Where(j => j.QuoteId == quoteId).Select(j => new QuoteJob(j.Id, j.Number)).FirstOrDefaultAsync(cancellationToken);

    public Task<QuoteApprovalLink?> ActiveLinkAsync(Guid quoteId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.QuoteApprovalLinks.AsNoTracking().FirstOrDefaultAsync(l => l.QuoteId == quoteId && l.RevokedAt == null && l.ExpiresAt > now, cancellationToken);

    public async Task<IReadOnlyList<UserApprovalLink>> ActiveLinksOfAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await (from l in db.QuoteApprovalLinks.Where(l => l.CreatedByUserId == userId && l.RevokedAt == null && l.ExpiresAt > now)
               join q in db.Quotes.WhereOpen() on l.QuoteId equals q.Id
               join c in db.Customers on q.CustomerId equals c.Id
               orderby q.Year, q.Sequence
               select new UserApprovalLink(l.Id, q.Id, q.Number, q.Title, c.Title, l.ExpiresAt))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> ReplaceLinkAsync(QuoteApprovalLink link, EventLogEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(entry);
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            await db.QuoteApprovalLinks
                .Where(l => l.QuoteId == link.QuoteId && l.RevokedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.RevokedAt, link.CreatedAt), cancellationToken)
                .ConfigureAwait(false);
            db.QuoteApprovalLinks.Add(link);
            db.EventLog.Add(entry);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Two parallel requests: one link stays in force (plan 0009, R-12).
                db.ChangeTracker.Clear();
                return false;
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    public async Task RevokeLinkAsync(Guid quoteId, Guid? linkId, EventLogEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var now = entry.OccurredAt;
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var revoked = await db.QuoteApprovalLinks
                .Where(l => l.QuoteId == quoteId && (linkId == null || l.Id == linkId) && l.RevokedAt == null && l.ExpiresAt > now)
                .ExecuteUpdateAsync(u => u.SetProperty(l => l.RevokedAt, now), cancellationToken)
                .ConfigureAwait(false);
            if (revoked == 0)
            {
                return;
            }

            db.EventLog.Add(entry);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public void Add(Quote quote) => db.Quotes.Add(quote);

    public void Add(EventLogEntry entry) => db.EventLog.Add(entry);

    public async Task<bool> SaveAsync(Quote quote, uint? expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var entry = db.Entry(quote);
        if (expectedVersion is { } version)
        {
            // R-11: the row is always rewritten and checked against the version the client read,
            // even when only a revision changed; a parallel change makes it match no row.
            entry.Property(q => q.Version).OriginalValue = version;
            entry.Property(q => q.UpdatedAt).IsModified = true;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && expectedVersion is not null)
        {
            // Two parallel revisions both wrote the next number: the later one loses (R-11).
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private IQueryable<Quote> Visible(Guid? visibleTo) =>
        db.Quotes.AsNoTracking().Where(q => visibleTo == null || q.ResponsibleUserId == visibleTo);
}
