using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Jobs;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Projections;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

/// <summary>Spec 0008 R-5: the projection's sources, through the tenant filter only (plan 0008, R-3/R-4).</summary>
internal sealed class ProjectionReadModel(ScorecardDbContext db, IOpenEndedPlans plans, ExpenseSchedule schedule) : IProjectionReadModel
{
    public async Task<ProjectionSources> GetSourcesAsync(Period currentMonth, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await plans.ExtendAsync(currentMonth, now, cancellationToken).ConfigureAwait(false);
        var waiting = await (from l in db.RevenueLines.AsNoTracking()
                             join j in db.Jobs on l.JobId equals j.Id
                             where l.Status == RevenueLineStatus.Waiting && j.Status == JobStatus.Active
                             select new ExpectedIncome(l.Period, l.Amount, j.Allocation != AllocationKind.OpenEnded || j.EndMonth != null))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var expenses = await schedule.InRangeAsync(currentMonth.AddMonths(1), currentMonth.AddMonths(CashProjection.MonthCount), cancellationToken).ConfigureAwait(false);
        return new ProjectionSources(waiting, [.. expenses.Select(e => e.Expense)]);
    }
}
