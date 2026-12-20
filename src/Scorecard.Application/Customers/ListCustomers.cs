using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Customers;

/// <summary>R-7: Sales sees every customer (to open quotes); Finance reads; the viewer does not.</summary>
[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record ListCustomersQuery : IQuery<Result<IReadOnlyList<CustomerView>>>;

public sealed class ListCustomersQueryHandler(ICustomerStore customers, ITenantContext caller)
    : IQueryHandler<ListCustomersQuery, Result<IReadOnlyList<CustomerView>>>
{
    public async ValueTask<Result<IReadOnlyList<CustomerView>>> Handle(ListCustomersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<CustomerView>>.Ok(await customers.ListAsync(CustomerRules.QuotesOf(caller), cancellationToken).ConfigureAwait(false));
}
