using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// Extends the open-ended plans whose 12-month horizon has moved (spec 0005 R-5; plan 0005, R-1). The
/// job row carries the last planned month and is version-checked, so of two parallel readers one adds
/// the month and the other finds nothing left to do. Its own context keeps it out of the caller's
/// unit of work.
/// </summary>
internal sealed partial class OpenEndedPlans(DbContextOptions<ScorecardDbContext> options, ITenantContext tenant, ILogger<OpenEndedPlans> logger) : IOpenEndedPlans
{
    private const int Attempts = 5;

    public async Task ExtendAsync(Period currentMonth, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var horizon = currentMonth.AddMonths(RevenueAllocation.HorizonMonths);
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var db = new ScorecardDbContext(options, tenant);
            await using (db.ConfigureAwait(false))
            {
                var due = await Due(db, horizon)
                    .OrderBy(j => j.Id)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (due.Count == 0)
                {
                    return;
                }

                foreach (var job in due)
                {
                    job.Extend(currentMonth, now);
                }

                try
                {
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Another reader extended one of them, or its owner changed it: look again.
                }
            }
        }

        await WarnIfShortAsync(horizon, cancellationToken).ConfigureAwait(false);
    }

    private static IQueryable<Job> Due(ScorecardDbContext db, Period horizon) =>
        db.Jobs.Where(j => j.Status == JobStatus.Active && j.Allocation == AllocationKind.OpenEnded && j.EndMonth == null && j.PlannedThrough < horizon);

    /// <summary>
    /// Every attempt lost its race. The read goes on, and the next one tries again, but until then a
    /// total can miss a month: the log has to say so. The rivals may have done the work, then it is quiet.
    /// </summary>
    private async Task WarnIfShortAsync(Period horizon, CancellationToken cancellationToken)
    {
        var db = new ScorecardDbContext(options, tenant);
        await using (db.ConfigureAwait(false))
        {
            var left = await Due(db, horizon).CountAsync(cancellationToken).ConfigureAwait(false);
            if (left > 0)
            {
                LogShort(logger, tenant.TenantId, left);
            }
        }
    }

    [LoggerMessage(EventId = 5000, EventName = "OpenEndedPlansShort", Level = LogLevel.Warning,
        Message = "Open-ended plans are not extended to the horizon: tenant {TenantId}, {JobsLeft} job(s) left")]
    private static partial void LogShort(ILogger logger, Guid tenantId, int jobsLeft);
}
