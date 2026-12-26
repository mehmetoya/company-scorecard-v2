using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// One conditional UPDATE per number, or per import (Known trap: read-increment-save loses counts under parallel
/// requests). The row is created on first use; a parallel first use loses the unique race and
/// simply increments the row the other created. The row stays locked by the UPDATE's transaction
/// until the value is read back, so the value read is this caller's own.
/// </summary>
internal sealed class QuoteNumbers(ScorecardDbContext db, ITenantContext tenant) : IQuoteNumbers
{
    public Task<int> NextAsync(int year, CancellationToken cancellationToken) => ReserveAsync(year, 1, cancellationToken);

    public async Task<int> ReserveAsync(int year, int count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var tenantId = tenant.TenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("A quote number needs a tenant.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await IncrementAsync(tenantId, year, count, cancellationToken).ConfigureAwait(false) is { } last)
            {
                return last - count + 1;
            }

            var first = new QuoteSequence { TenantId = tenantId, Year = year, Last = count };
            try
            {
                // Inside an import's transaction EF sets a savepoint, so losing this race does not end it.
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

    /// <summary>The counter's new value, or null when the year has no row yet. Joins the caller's transaction if there is one.</summary>
    private async Task<int?> IncrementAsync(Guid tenantId, int year, int count, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await UpdateAsync().ConfigureAwait(false);
        }

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var value = await UpdateAsync().ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return value;
        }

        async Task<int?> UpdateAsync()
        {
            var counter = db.QuoteSequences.Where(s => s.TenantId == tenantId && s.Year == year);
            return await counter.ExecuteUpdateAsync(u => u.SetProperty(s => s.Last, s => s.Last + count), cancellationToken).ConfigureAwait(false) == 1
                ? await counter.Select(s => s.Last).SingleAsync(cancellationToken).ConfigureAwait(false)
                : null;
        }
    }
}
