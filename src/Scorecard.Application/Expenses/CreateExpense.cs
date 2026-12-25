using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>R-1: Owner and Finance add an expense, also one in the future.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record CreateExpenseCommand(ExpenseInput Input) : ICommand<Result<ExpenseDetail>>;

public sealed class CreateExpenseCommandValidator : AbstractValidator<CreateExpenseCommand>
{
    public CreateExpenseCommandValidator() => ExpenseRules.Fields(this, c => c.Input);
}

public sealed class CreateExpenseCommandHandler(IExpenseStore store, ITenantContext caller, TimeProvider clock) : ICommandHandler<CreateExpenseCommand, Result<ExpenseDetail>>
{
    public async ValueTask<Result<ExpenseDetail>> Handle(CreateExpenseCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var terms = ExpenseRules.Terms(command.Input);
        var (expense, error) = Expense.Create(Guid.CreateVersion7(now), caller.TenantId, terms, now);
        if (error is not null)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.Invalid(error));
        }

        // Another organization's category is as unknown as a missing one.
        if (await store.CategoryNameAsync(terms.CategoryId, cancellationToken).ConfigureAwait(false) is not { } category)
        {
            return Result<ExpenseDetail>.Fail(ExpenseRules.NotFound);
        }

        store.Add(expense!);
        store.Add(ExpenseRules.Event(caller.TenantId, expense!.Id, "Expense", "expense.added", null, ExpenseRules.Describe(expense, category), caller.UserId, now));
        await store.SaveAsync(expense, null, cancellationToken).ConfigureAwait(false);
        return Result<ExpenseDetail>.Ok((await store.DetailAsync(expense.Id, cancellationToken).ConfigureAwait(false))!);
    }
}
