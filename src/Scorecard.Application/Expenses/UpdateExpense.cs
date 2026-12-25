using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>R-1/R-2: replaces an expense's values; a monthly expense changes in all of its months.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record UpdateExpenseCommand(Guid Id, uint? Version, ExpenseInput Input) : ICommand<Result<ExpenseDetail>>;

public sealed class UpdateExpenseCommandValidator : AbstractValidator<UpdateExpenseCommand>
{
    public UpdateExpenseCommandValidator()
    {
        ExpenseRules.Version(this, c => c.Version);
        ExpenseRules.Fields(this, c => c.Input);
    }
}

public sealed class UpdateExpenseCommandHandler(IExpenseStore store, ITenantContext caller, TimeProvider clock) : ICommandHandler<UpdateExpenseCommand, Result<ExpenseDetail>>
{
    public async ValueTask<Result<ExpenseDetail>> Handle(UpdateExpenseCommand command, CancellationToken cancellationToken)
    {
        var expense = await store.FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (expense is null)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.NotFound);
        }

        if (expense.Version != command.Version)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.Changed);
        }

        var now = clock.GetUtcNow();
        var terms = ExpenseRules.Terms(command.Input);
        var before = ExpenseRules.Describe(expense, (await store.CategoryNameAsync(expense.CategoryId, cancellationToken).ConfigureAwait(false))!);
        var category = await store.CategoryNameAsync(terms.CategoryId, cancellationToken).ConfigureAwait(false);
        if (category is null)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.NotFound);
        }

        if (expense.Edit(terms, now) is { } error)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.Invalid(error));
        }

        store.Add(ExpenseRules.Event(caller.TenantId, expense.Id, "Expense", "expense.edited", before, ExpenseRules.Describe(expense, category), caller.UserId, now));
        if (!await store.SaveAsync(expense, command.Version, cancellationToken).ConfigureAwait(false))
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.Changed);
        }

        return await store.DetailAsync(expense.Id, cancellationToken).ConfigureAwait(false) is { } detail
            ? Result<ExpenseDetail>.Ok(detail)
            : Result<ExpenseDetail>.Fail(ExpenseRules.NotFound);
    }
}
