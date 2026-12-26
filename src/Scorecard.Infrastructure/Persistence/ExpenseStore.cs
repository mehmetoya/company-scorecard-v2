using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Expenses;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Infrastructure.ReadModels;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Expenses and their categories through the tenant filter only.</summary>
internal sealed class ExpenseStore(ScorecardDbContext db, ExpenseSchedule schedule) : IExpenseStore
{
    private static readonly StringComparer Turkish = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public async Task<IReadOnlyList<CategoryView>> CategoriesAsync(CancellationToken cancellationToken)
    {
        var categories = await db.ExpenseCategories.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. categories.OrderBy(c => c.DefaultOrder ?? int.MaxValue).ThenBy(c => c.Name, Turkish).Select(c => new CategoryView(c.Id, c.Name))];
    }

    public Task<string?> CategoryNameAsync(Guid id, CancellationToken cancellationToken) =>
        db.ExpenseCategories.Where(c => c.Id == id).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);

    public Task<string?> CategoryWithKeyAsync(string nameKey, CancellationToken cancellationToken) =>
        db.ExpenseCategories.Where(c => c.NameKey == nameKey).Select(c => c.Name).FirstOrDefaultAsync(cancellationToken);

    public void Add(ExpenseCategory category) => db.ExpenseCategories.Add(category);

    public async Task<bool> SaveCategoryAsync(CancellationToken cancellationToken)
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

    public Task<IReadOnlyList<(Expense Expense, string CategoryName)>> InMonthAsync(Period month, CancellationToken cancellationToken) =>
        schedule.InRangeAsync(month, month, cancellationToken);

    public async Task<(Period First, Period Last)?> SpanAsync(CancellationToken cancellationToken)
    {
        var dates = await db.Expenses.GroupBy(_ => 1)
            .Select(g => new { First = g.Min(e => e.Date), Last = g.Max(e => e.Date) })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (dates is null)
        {
            return null;
        }

        var end = await db.Expenses.Where(e => e.LastMonth != null).OrderByDescending(e => e.LastMonth).Select(e => e.LastMonth)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var last = new Period(dates.Last.Year, dates.Last.Month);
        return (new Period(dates.First.Year, dates.First.Month), end is { } series && series > last ? series : last);
    }

    public Task<Expense?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Expenses.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<ExpenseDetail?> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await (from e in db.Expenses.AsNoTracking()
                         join c in db.ExpenseCategories on e.CategoryId equals c.Id
                         where e.Id == id
                         select new { Expense = e, c.Name })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return row is null
            ? null
            : new ExpenseDetail(
                row.Expense.Id, row.Expense.Date, row.Expense.CategoryId, row.Name, row.Expense.Amount, row.Expense.Description,
                row.Expense.Recurrence, row.Expense.LastMonth?.ToString(), row.Expense.Version);
    }

    public void Add(Expense expense) => db.Expenses.Add(expense);

    public void Remove(Expense expense) => db.Expenses.Remove(expense);

    public void Add(EventLogEntry entry) => db.EventLog.Add(entry);

    public async Task<bool> SaveAsync(Expense expense, uint? expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expense);
        if (expectedVersion is { } version)
        {
            var entry = db.Entry(expense);
            entry.Property(e => e.Version).OriginalValue = version;
            if (entry.State != EntityState.Deleted)
            {
                // The row is always rewritten, so every edit has a version of its own.
                entry.Property(e => e.UpdatedAt).IsModified = true;
            }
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
    }
}
