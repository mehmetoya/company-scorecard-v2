using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.PublicQuotes;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>One link's quote. After the lookup every query and save runs in the link's tenant.</summary>
internal sealed class PublicQuoteStore(ScorecardDbContext db, PublicLinkLookup links) : IPublicQuoteStore
{
    public Task<QuoteApprovalLink?> FindLinkAsync(QuoteLinkKey key, DateTimeOffset now, CancellationToken cancellationToken) =>
        links.FindValidAsync(key, now, cancellationToken);

    public Task<Quote> QuoteAsync(Guid quoteId, CancellationToken cancellationToken) =>
        db.Quotes.Include(q => q.Revisions).SingleAsync(q => q.Id == quoteId, cancellationToken);

    public Task<QuoteApproval?> ApprovalAsync(Guid quoteId, CancellationToken cancellationToken) =>
        db.QuoteApprovals.AsNoTracking().FirstOrDefaultAsync(a => a.QuoteId == quoteId, cancellationToken);

    public void Add(QuoteApproval approval) => db.QuoteApprovals.Add(approval);

    public void Add(EventLogEntry entry) => db.EventLog.Add(entry);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The quote or the link was changed after it was read (xmin, plan 0009 R-4).
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: OneApprovalPerQuoteIndex or JobStore.OneJobPerQuoteIndex })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    internal const string OneApprovalPerQuoteIndex = "ix_quote_approvals_tenant_id_quote_id";
}
