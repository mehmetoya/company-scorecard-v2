using Scorecard.Application.Scorecard;
using Scorecard.Domain.Common;

namespace Scorecard.Infrastructure.ReadModels;

internal sealed class ScorecardReadModel(ExpenseSchedule schedule) : IScorecardReadModel
{
    // Spec 0001 has no quote, job, revenue line or target tables; their specs replace the empty lists.
    public async Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var expenses = await ExpensesAsync(first, last, cancellationToken).ConfigureAwait(false);
        return new ScorecardSources([], [], expenses, [], []);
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
}
