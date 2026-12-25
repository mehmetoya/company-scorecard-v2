using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Common;
using Scorecard.Application.Jobs;
using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

/// <summary>Read through the tenant filter only; the open quotes are never cached (docs/architecture.md).</summary>
internal sealed class ScorecardReadModel(ScorecardDbContext db, IOpenEndedPlans plans, ExpenseSchedule schedule, ICurrentOrganization organization, TimeProvider clock) : IScorecardReadModel
{
    public async Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var targets = await TargetsAsync(first, last, cancellationToken).ConfigureAwait(false);
        var (collections, openLines) = await RevenueLinesAsync(first, last, cancellationToken).ConfigureAwait(false);
        var openQuotes = await db.Quotes.AsNoTracking().WhereOpen().CurrentAmounts().ToListAsync(cancellationToken).ConfigureAwait(false);
        var expenses = await ExpensesAsync(first, last, cancellationToken).ConfigureAwait(false);
        return new ScorecardSources(targets, collections, expenses, openQuotes, openLines);
    }

    /// <summary>Spec 0008 R-2/R-4: a monthly expense appears once in each month it counts in.</summary>
    private async Task<IReadOnlyList<ExpenseInPeriod>> ExpensesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var expenses = await schedule.InRangeAsync(first, last, cancellationToken).ConfigureAwait(false);
        var months = Enumerable.Range(0, first.MonthsUntil(last) + 1).Select(first.AddMonths).ToList();
        return
        [
            .. from e in expenses
               from month in months
               where e.Expense.OccursOn(month) is not null
               select new ExpenseInPeriod(month, e.CategoryName, e.Expense.Amount),
        ];
    }

    /// <summary>
    /// Spec 0006: collected and waiting lines come from one statement, so a collection recorded meanwhile
    /// never shows the same line as both. Open-ended plans are filled first; a plan nobody opened for
    /// months would hide its overdue lines (plan 0006, R-6/R-7).
    /// </summary>
    private async Task<(IReadOnlyList<AmountInPeriod> Collections, IReadOnlyList<OpenRevenueLine> Open)> RevenueLinesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        if (await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false) is { } now)
        {
            await plans.ExtendAsync(now.Month, now.Instant, cancellationToken).ConfigureAwait(false);
        }

        var firstDay = new DateOnly(first.Year, first.Month, 1);
        var lastDay = last.LastDay;
        var rows = await (from l in db.RevenueLines.AsNoTracking()
                          join j in db.Jobs on l.JobId equals j.Id
                          where (l.Status == RevenueLineStatus.Waiting && j.Status == JobStatus.Active)
                              || (l.Status == RevenueLineStatus.Collected && l.CollectedOn >= firstDay && l.CollectedOn <= lastDay)
                          orderby l.Period, j.Sequence, l.SplitFromId != null, l.Id
                          select new { j.Title, l.Period, l.Amount, l.CollectedOn })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (
            [.. rows.Where(r => r.CollectedOn is not null).Select(r => new AmountInPeriod(new Period(r.CollectedOn!.Value.Year, r.CollectedOn.Value.Month), r.Amount))],
            [.. rows.Where(r => r.CollectedOn is null).Select(r => new OpenRevenueLine(r.Title, r.Period, r.Amount))]);
    }

    /// <summary>Month targets only: the quarter typed by hand never reaches the scorecard (BR-7, spec 0007 R-3).</summary>
    private async Task<IReadOnlyList<AmountInPeriod>> TargetsAsync(Period first, Period last, CancellationToken cancellationToken) =>
        await db.MonthTargets
            .Where(m => m.Period >= first && m.Period <= last && m.Amount != null)
            .Select(m => new AmountInPeriod(m.Period, m.Amount!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
