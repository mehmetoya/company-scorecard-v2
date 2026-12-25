using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>What was deleted; its last values stay in the event log.</summary>
public sealed record DeletedExpense(Guid Id);

/// <summary>R-1: deletes an expense; a monthly one leaves all of its months.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record DeleteExpenseCommand(Guid Id, uint? Version) : ICommand<Result<DeletedExpense>>;

public sealed class DeleteExpenseCommandValidator : AbstractValidator<DeleteExpenseCommand>
{
    public DeleteExpenseCommandValidator() => ExpenseRules.Version(this, c => c.Version);
}

public sealed class DeleteExpenseCommandHandler(IExpenseStore store, ITenantContext caller, TimeProvider clock) : ICommandHandler<DeleteExpenseCommand, Result<DeletedExpense>>
{
    public async ValueTask<Result<DeletedExpense>> Handle(DeleteExpenseCommand command, CancellationToken cancellationToken)
    {
        var expense = await store.FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (expense is null)
        {
            return Result<DeletedExpense>.Fail(ExpenseRules.NotFound);
        }

        if (expense.Version != command.Version)
        {
            return Result<DeletedExpense>.Fail(ExpenseRules.Changed);
        }

        var before = ExpenseRules.Describe(expense, (await store.CategoryNameAsync(expense.CategoryId, cancellationToken).ConfigureAwait(false))!);
        store.Remove(expense);
        store.Add(ExpenseRules.Event(caller.TenantId, expense.Id, "Expense", "expense.deleted", before, null, caller.UserId, clock.GetUtcNow()));
        return await store.SaveAsync(expense, command.Version, cancellationToken).ConfigureAwait(false)
            ? Result<DeletedExpense>.Ok(new DeletedExpense(expense.Id))
            : Result<DeletedExpense>.Fail(ExpenseRules.Changed);
    }
}
