using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>One expense in a month's list; <see cref="OccursOn"/> is the day it counts on in that month.</summary>
public sealed record ExpenseListItem(
    Guid Id, DateOnly OccursOn, DateOnly Date, Guid CategoryId, string CategoryName, Money Amount, string? Description,
    ExpenseRecurrence Recurrence, string? LastMonth, uint Version);

/// <summary>
/// A month's expenses: its whole total, and the total of the rows the filter left; with the months of the
/// organization's first and last expense, so that the page can offer every month that has one (B-29).
/// </summary>
public sealed record ExpenseList(string Month, Money MonthTotal, Money ListTotal, IReadOnlyList<ExpenseListItem> Items, string? FirstMonth, string? LastMonth);

/// <summary>R-1/R-2: the expenses that count in a month; without a month, the organization's current one.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record ListExpensesQuery(string? Month, Guid? CategoryId) : IQuery<Result<ExpenseList>>;

public sealed class ListExpensesQueryValidator : AbstractValidator<ListExpensesQuery>
{
    public ListExpensesQueryValidator() =>
        RuleFor(q => q.Month).Must(m => string.IsNullOrEmpty(m) || Period.TryParse(m, out _)).WithMessage("Ay geçersiz.").OverridePropertyName("month");
}

public sealed class ListExpensesQueryHandler(IExpenseStore store, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<ListExpensesQuery, Result<ExpenseList>>
{
    public async ValueTask<Result<ExpenseList>> Handle(ListExpensesQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        var unknownCategory = query.CategoryId is { } id && await store.CategoryNameAsync(id, cancellationToken).ConfigureAwait(false) is null;
        if (now is null || unknownCategory)
        {
            return Result<ExpenseList>.Fail(ExpenseRules.NotFound);
        }

        var month = Period.TryParse(query.Month, out var asked) ? asked : now.Month;
        var all = await store.InMonthAsync(month, cancellationToken).ConfigureAwait(false);
        var items = all
            .Where(e => query.CategoryId is null || e.Expense.CategoryId == query.CategoryId)
            .Select(e => Item(e.Expense, e.CategoryName, month))
            .OrderByDescending(i => i.OccursOn)
            .ThenByDescending(i => i.Amount)
            .ThenBy(i => i.Id)
            .ToList();
        var span = await store.SpanAsync(cancellationToken).ConfigureAwait(false);
        return Result<ExpenseList>.Ok(new ExpenseList(
            month.ToString(), Money.Sum(all.Select(e => e.Expense.Amount)), Money.Sum(items.Select(i => i.Amount)), items,
            span?.First.ToString(), span?.Last.ToString()));
    }

    private static ExpenseListItem Item(Expense e, string category, Period month) => new(
        e.Id, e.OccursOn(month)!.Value, e.Date, e.CategoryId, category, e.Amount, e.Description, e.Recurrence, e.LastMonth?.ToString(), e.Version);
}
