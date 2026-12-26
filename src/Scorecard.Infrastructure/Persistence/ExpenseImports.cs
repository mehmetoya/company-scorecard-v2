using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Expenses;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Through the tenant filter only.</summary>
internal sealed class ExpenseImports(ScorecardDbContext db) : IExpenseImports
{
    public async Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        (await db.Expenses.Where(e => e.ImportKey != null && keys.Contains(e.ImportKey)).Select(e => e.ImportKey!).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<string, CategoryView>> CategoriesAsync(IReadOnlyCollection<string> nameKeys, CancellationToken cancellationToken) =>
        await db.ExpenseCategories.Where(c => nameKeys.Contains(c.NameKey))
            .ToDictionaryAsync(c => c.NameKey, c => new CategoryView(c.Id, c.Name), StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

    public void Add(IEnumerable<Expense> expenses, IEnumerable<EventLogEntry> events)
    {
        db.Expenses.AddRange(expenses);
        db.EventLog.AddRange(events);
    }
}
