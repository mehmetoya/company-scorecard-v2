using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>A customer an imported quote may name.</summary>
public sealed record ImportCustomer(Guid Id, string Title);

/// <summary>What importing quotes reads and writes, in the caller's organization only (spec 0012).</summary>
public interface IQuoteImports
{
    /// <summary>The e-mail as accounts compare it, not by Turkish folding (plan 0012, R-3).</summary>
    string NormalizeEmail(string email);

    /// <summary>The caller's own e-mail, normalized.</summary>
    Task<string> OwnEmailAsync(CancellationToken cancellationToken);

    /// <summary>Which of these import keys a quote already carries.</summary>
    Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>The customers with these title keys, by key.</summary>
    Task<IReadOnlyDictionary<string, ImportCustomer>> CustomersAsync(IReadOnlyCollection<string> titleKeys, CancellationToken cancellationToken);

    /// <summary>The active Owner and Sales users with these normalized e-mails, by e-mail.</summary>
    Task<IReadOnlyDictionary<string, Guid>> AssigneesAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken);

    /// <summary>Saved by the import (<see cref="Common.Import.IImportUnit"/>).</summary>
    void Add(IEnumerable<Quote> quotes, IEnumerable<EventLogEntry> events);
}
