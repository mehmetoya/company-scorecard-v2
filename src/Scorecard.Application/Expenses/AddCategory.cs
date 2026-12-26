using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>R-3: Owner and Finance add a category; the name is unique by Turkish folding.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record AddCategoryCommand(string? Name) : ICommand<Result<CategoryView>>;

public sealed class AddCategoryCommandValidator : AbstractValidator<AddCategoryCommand>
{
    public AddCategoryCommandValidator() => TypedText.OneLine(this, c => c.Name, "name", "Kategori adı");
}

public sealed class AddCategoryCommandHandler(IExpenseStore store, ITenantContext caller, TimeProvider clock) : ICommandHandler<AddCategoryCommand, Result<CategoryView>>
{
    public async ValueTask<Result<CategoryView>> Handle(AddCategoryCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var (category, error) = ExpenseCategory.Create(Guid.CreateVersion7(now), caller.TenantId, command.Name);
        if (error is not null)
        {
            return Result<CategoryView>.Fail(ExpenseRules.Invalid(error));
        }

        if (await store.CategoryWithKeyAsync(category!.NameKey, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return Result<CategoryView>.Fail(ExpenseRules.CategoryExists(existing));
        }

        store.Add(category);
        store.Add(ExpenseRules.Event(caller.TenantId, category.Id, "ExpenseCategory", "expense_category.added", null, category.Name, caller.UserId, now));
        if (await store.SaveCategoryAsync(cancellationToken).ConfigureAwait(false))
        {
            return Result<CategoryView>.Ok(new CategoryView(category.Id, category.Name));
        }

        // Lost a race for the name: tell which category took it.
        var winner = await store.CategoryWithKeyAsync(category.NameKey, cancellationToken).ConfigureAwait(false);
        return Result<CategoryView>.Fail(ExpenseRules.CategoryExists(winner ?? category.Name));
    }
}
