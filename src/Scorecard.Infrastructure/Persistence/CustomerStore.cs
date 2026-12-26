using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scorecard.Application.Customers;
using Scorecard.Domain.Customers;
using Scorecard.Domain.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Every query goes through the tenant filter; no tenant id is ever passed in.</summary>
internal sealed class CustomerStore(ScorecardDbContext db) : ICustomerStore
{
    public async Task<IReadOnlyList<CustomerView>> ListAsync(Guid? quotesOf, CancellationToken cancellationToken) =>
        await Views(db.Customers.OrderBy(c => c.TitleKey), quotesOf).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<CustomerView?> GetViewAsync(Guid id, Guid? quotesOf, CancellationToken cancellationToken) =>
        Views(db.Customers.Where(c => c.Id == id), quotesOf).FirstOrDefaultAsync(cancellationToken);

    public Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> TitleKeyTakenAsync(string titleKey, Guid? except, CancellationToken cancellationToken) =>
        db.Customers.AnyAsync(c => c.TitleKey == titleKey && (except == null || c.Id != except), cancellationToken);

    public void Add(Customer customer) => db.Customers.Add(customer);

    public async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private IQueryable<CustomerView> Views(IQueryable<Customer> customers, Guid? quotesOf) =>
        customers.AsNoTracking().Select(c => new CustomerView(
            c.Id,
            c.Title,
            c.ContactName,
            c.Email,
            c.Phone,
            db.Quotes.Count(q => q.CustomerId == c.Id
                && (q.Status == QuoteStatus.Draft || q.Status == QuoteStatus.Sent || q.Status == QuoteStatus.InRevision)
                && (quotesOf == null || q.ResponsibleUserId == quotesOf)),
            c.Tags));
}
