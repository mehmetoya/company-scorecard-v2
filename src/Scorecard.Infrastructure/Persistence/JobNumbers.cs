using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The counter of <see cref="QuoteNumbers"/> without the year, on a context of its own: creating the
/// first row saves, and on the request's context that would also write the caller's pending changes,
/// closing a quote before its job exists (Known trap; plan 0005, R-3).
/// </summary>
internal sealed class JobNumbers(DbContextOptions<ScorecardDbContext> options, ITenantContext tenant) : IJobNumbers
{
    public async Task<int> NextAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("A job number needs a tenant.");
        }

        var db = new ScorecardDbContext(options, tenant);
        await using (db.ConfigureAwait(false))
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                if (await IncrementAsync(db, tenantId, cancellationToken).ConfigureAwait(false) is { } next)
                {
                    return next;
                }

                var first = new JobSequence { TenantId = tenantId, Last = 1 };
                try
                {
                    db.JobSequences.Add(first);
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    return 1;
                }
                catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                {
                    // Another first job created the row: increment it instead.
                    db.Entry(first).State = EntityState.Detached;
                }
            }
        }

        throw new InvalidOperationException("No job number could be allocated.");
    }

    /// <summary>One conditional UPDATE, read back under its row lock; null when the row does not exist yet.</summary>
    private static async Task<int?> IncrementAsync(ScorecardDbContext db, Guid tenantId, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var updated = await db.JobSequences
                .Where(s => s.TenantId == tenantId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.Last, s => s.Last + 1), cancellationToken)
                .ConfigureAwait(false);
            if (updated == 0)
            {
                return null;
            }

            var value = await db.JobSequences.Where(s => s.TenantId == tenantId).Select(s => s.Last).SingleAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return value;
        }
    }
}
