using Microsoft.EntityFrameworkCore;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Infrastructure.Persistence;

namespace Scorecard.Infrastructure.ReadModels;

/// <summary>
/// The expenses that count at least once between two months (spec 0008, R-2), each with its category's
/// name. The expense list, the scorecard and the projection all read through it, so they agree;
/// <see cref="Expense.OccursOn"/> says in which months each one counts.
/// </summary>
internal sealed class ExpenseSchedule(ScorecardDbContext db)
{
    public async Task<IReadOnlyList<(Expense Expense, string CategoryName)>> InRangeAsync(Period first, Period last, CancellationToken cancellationToken)
    {
        var firstDay = new DateOnly(first.Year, first.Month, 1);
        var lastDay = new DateOnly(last.Year, last.Month, DateTime.DaysInMonth(last.Year, last.Month));
        var rows = await (from e in db.Expenses.AsNoTracking()
                          join c in db.ExpenseCategories on e.CategoryId equals c.Id
                          where e.Date <= lastDay
                              && (e.Date >= firstDay || (e.Recurrence == ExpenseRecurrence.Monthly && (e.LastMonth == null || e.LastMonth >= first)))
                          select new { Expense = e, c.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. rows.Select(r => (r.Expense, r.Name))];
    }
}
