using Scorecard.Domain.Customers;

namespace Scorecard.Application.Customers;

/// <summary>Customers of the caller's organization, many at a time (spec 0012).</summary>
public interface ICustomerImports
{
    /// <summary>Which of these title keys already have a customer.</summary>
    Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> titleKeys, CancellationToken cancellationToken);

    /// <summary>Saved by the import (<see cref="Common.Import.IImportUnit"/>).</summary>
    void Add(IEnumerable<Customer> customers);
}
