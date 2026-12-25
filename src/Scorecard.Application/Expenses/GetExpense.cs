using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Expenses;

/// <summary>One expense, for its edit form.</summary>
[AllowRoles(Role.Owner, Role.Finance)]
public sealed record GetExpenseQuery(Guid Id) : IQuery<Result<ExpenseDetail>>;

public sealed class GetExpenseQueryHandler(IExpenseStore store) : IQueryHandler<GetExpenseQuery, Result<ExpenseDetail>>
{
    public async ValueTask<Result<ExpenseDetail>> Handle(GetExpenseQuery query, CancellationToken cancellationToken) =>
        await store.DetailAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } detail
            ? Result<ExpenseDetail>.Ok(detail)
            : Result<ExpenseDetail>.Fail(ExpenseRules.NotFound);
}
