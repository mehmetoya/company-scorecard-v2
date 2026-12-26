using Scorecard.Domain.Customers;

namespace Scorecard.Application.Customers;

/// <summary>A customer as the list shows it; the open-quote count covers the quotes the caller may see.</summary>
public sealed record CustomerView(Guid Id, string Title, string? ContactName, string? Email, string? Phone, int OpenQuoteCount, IReadOnlyList<string> Tags);

/// <summary>Customers of the caller's organization only (the tenant filter scopes every query).</summary>
public interface ICustomerStore
{
    /// <param name="quotesOf">Count only quotes of this responsible user (Sales); null counts every quote.</param>
    Task<IReadOnlyList<CustomerView>> ListAsync(Guid? quotesOf, CancellationToken cancellationToken);

    Task<CustomerView?> GetViewAsync(Guid id, Guid? quotesOf, CancellationToken cancellationToken);

    /// <summary>Tracked, for a change; null when it does not exist in the caller's organization.</summary>
    Task<Customer?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> TitleKeyTakenAsync(string titleKey, Guid? except, CancellationToken cancellationToken);

    void Add(Customer customer);

    /// <summary>False when the title key was taken in the meantime (unique index).</summary>
    Task<bool> SaveAsync(CancellationToken cancellationToken);
}
