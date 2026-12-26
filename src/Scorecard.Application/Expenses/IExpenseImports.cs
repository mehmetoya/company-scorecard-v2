using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;

namespace Scorecard.Application.Expenses;

/// <summary>What importing expenses reads and writes, in the caller's organization only (spec 0012).</summary>
public interface IExpenseImports
{
    /// <summary>Which of these import keys an expense already carries.</summary>
    Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>The categories with these name keys, by key.</summary>
    Task<IReadOnlyDictionary<string, CategoryView>> CategoriesAsync(IReadOnlyCollection<string> nameKeys, CancellationToken cancellationToken);

    /// <summary>Saved by the import (<see cref="Common.Import.IImportUnit"/>).</summary>
    void Add(IEnumerable<Expense> expenses, IEnumerable<EventLogEntry> events);
}
