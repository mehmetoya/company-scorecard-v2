using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Common;
using Scorecard.Application.Common.Import;
using Scorecard.Domain.Common;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Locks the organization's row first, as every write that spans records does, then the quote counter: a
/// quote opened by hand takes only the second lock, so the two cannot deadlock (plan 0012, R-4).
/// </summary>
internal sealed class ImportUnit(ScorecardDbContext db, ITenantContext caller) : IImportUnit
{
    public async Task<bool> RunAsync(Func<CancellationToken, Task<bool>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!await UserLinks.LockOrganizationAsync(db, caller.TenantId, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException("An import needs the caller's organization.");
            }

            if (!await work(cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public void AddEvent(string summary, DateTimeOffset now) =>
        db.EventLog.Add(new EventLogEntry(Guid.CreateVersion7(now), caller.TenantId, "Import", Guid.CreateVersion7(now), "import.completed", null, summary, caller.UserId, now));
}
