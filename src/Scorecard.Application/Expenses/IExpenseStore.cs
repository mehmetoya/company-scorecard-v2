using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;

namespace Scorecard.Application.Expenses;

public sealed record CategoryView(Guid Id, string Name);

/// <summary>An expense with its category's name; <see cref="Date"/> is a monthly expense's first day.</summary>
public sealed record ExpenseDetail(
    Guid Id, DateOnly Date, Guid CategoryId, string CategoryName, Money Amount, string? Description,
    ExpenseRecurrence Recurrence, string? LastMonth, uint Version);

/// <summary>Expenses and categories of the caller's organization only (tenant filter).</summary>
public interface IExpenseStore
{
    /// <summary>The starting list in its own order, then the added ones by Turkish alphabet.</summary>
    Task<IReadOnlyList<CategoryView>> CategoriesAsync(CancellationToken cancellationToken);

    /// <summary>Null when the organization has no such category.</summary>
    Task<string?> CategoryNameAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The name of the category that already uses this key, or null.</summary>
    Task<string?> CategoryWithKeyAsync(string nameKey, CancellationToken cancellationToken);

    void Add(ExpenseCategory category);

    /// <summary>False when the name was taken in the meantime (unique index); nothing was written.</summary>
    Task<bool> SaveCategoryAsync(CancellationToken cancellationToken);

    /// <summary>The expenses that count in the month, each with its category's name.</summary>
    Task<IReadOnlyList<(Expense Expense, string CategoryName)>> InMonthAsync(Period month, CancellationToken cancellationToken);

    /// <summary>
    /// The first and the last month an expense names: its own, or the last month of a series. One without
    /// an end does not reach further than its start. Null without expenses.
    /// </summary>
    Task<(Period First, Period Last)?> SpanAsync(CancellationToken cancellationToken);

    /// <summary>Tracked, for a change.</summary>
    Task<Expense?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<ExpenseDetail?> DetailAsync(Guid id, CancellationToken cancellationToken);

    void Add(Expense expense);

    void Remove(Expense expense);

    void Add(EventLogEntry entry);

    /// <summary>
    /// Saves the expense and its event in one transaction; false when someone changed or deleted the
    /// expense after <paramref name="expectedVersion"/> was read, and then nothing is written (R-6).
    /// </summary>
    Task<bool> SaveAsync(Expense expense, uint? expectedVersion, CancellationToken cancellationToken);
}
