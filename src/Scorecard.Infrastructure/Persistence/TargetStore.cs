using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Targets;
using Scorecard.Domain.Common;
using Scorecard.Domain.Targets;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Targets through the tenant filter only.</summary>
internal sealed class TargetStore(ScorecardDbContext db) : ITargetStore
{
    // One query, so the version always belongs to the amounts read with it.
    public Task<TargetYear?> FindAsync(int fiscalYear, CancellationToken cancellationToken) =>
        db.TargetYears.Include("months").Include("quarters").AsSingleQuery().FirstOrDefaultAsync(y => y.FiscalYear == fiscalYear, cancellationToken);

    public async Task<IReadOnlyList<int>> YearsAsync(CancellationToken cancellationToken) =>
        await db.TargetYears.Select(y => y.FiscalYear).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EventLogEntry>> EventsAsync(IReadOnlyCollection<Guid> cellIds, CancellationToken cancellationToken) =>
        await db.EventLog.AsNoTracking().Where(e => cellIds.Contains(e.EntityId)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public void Add(TargetYear year) => db.TargetYears.Add(year);

    public void Add(EventLogEntry entry) => db.EventLog.Add(entry);

    public async Task<bool> SaveAsync(TargetYear year, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(year);
        var entry = db.Entry(year);
        if (entry.State != EntityState.Added)
        {
            // R-6: the year's row is always rewritten and checked against the version it was read
            // with, even when only a month changed; a parallel save makes it match no row.
            entry.Property(y => y.UpdatedAt).IsModified = true;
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
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two parallel first saves of one year: the later one loses.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
