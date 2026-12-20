using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// One conditional UPDATE per number (Known trap: read-increment-save loses counts under parallel
/// requests). The row is created on first use; a parallel first use loses the unique race and
/// simply increments the row the other created. The row stays locked by the UPDATE's transaction
/// until the value is read back, so the value read is this caller's own.
/// </summary>
internal sealed class QuoteNumbers(ScorecardDbContext db, ITenantContext tenant) : IQuoteNumbers
{
    public async Task<int> NextAsync(int year, CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("A quote number needs a tenant.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (transaction.ConfigureAwait(false))
            {
                var updated = await db.QuoteSequences
                    .Where(s => s.TenantId == tenantId && s.Year == year)
                    .ExecuteUpdateAsync(u => u.SetProperty(s => s.Last, s => s.Last + 1), cancellationToken)
                    .ConfigureAwait(false);
                if (updated == 1)
                {
                    var value = await db.QuoteSequences
                        .Where(s => s.TenantId == tenantId && s.Year == year)
                        .Select(s => s.Last)
                        .SingleAsync(cancellationToken)
                        .ConfigureAwait(false);
                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return value;
                }
            }

            var first = new QuoteSequence { TenantId = tenantId, Year = year, Last = 1 };
            try
            {
                db.QuoteSequences.Add(first);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return 1;
            }
            catch (DbUpdateException)
            {
                // Another first quote of the year created the row: increment it instead.
                db.Entry(first).State = EntityState.Detached;
            }
        }

        throw new InvalidOperationException("No quote number could be allocated.");
    }
}
