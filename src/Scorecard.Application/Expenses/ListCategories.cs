using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>R-3: the organization's categories, for the form and the list's filter.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record ListCategoriesQuery : IQuery<Result<IReadOnlyList<CategoryView>>>;

public sealed class ListCategoriesQueryHandler(IExpenseStore store) : IQueryHandler<ListCategoriesQuery, Result<IReadOnlyList<CategoryView>>>
{
    public async ValueTask<Result<IReadOnlyList<CategoryView>>> Handle(ListCategoriesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CategoryView>>.Ok(await store.CategoriesAsync(cancellationToken).ConfigureAwait(false));
}
