using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Customers;
using Scorecard.Domain.Customers;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Through the tenant filter only.</summary>
internal sealed class CustomerImports(ScorecardDbContext db) : ICustomerImports
{
    public async Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> titleKeys, CancellationToken cancellationToken) =>
        (await db.Customers.Where(c => titleKeys.Contains(c.TitleKey)).Select(c => c.TitleKey).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

    public void Add(IEnumerable<Customer> customers) => db.Customers.AddRange(customers);
}
