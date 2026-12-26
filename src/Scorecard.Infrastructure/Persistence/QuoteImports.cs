using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scorecard.Application.Quotes;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Scorecard.Infrastructure.Identity;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>Quotes and customers through the tenant filter; users, which have none, through the user directory.</summary>
internal sealed class QuoteImports(ScorecardDbContext db, UserDirectory users, ILookupNormalizer normalizer) : IQuoteImports
{
    public string NormalizeEmail(string email) => normalizer.NormalizeEmail(email);

    public Task<string> OwnEmailAsync(CancellationToken cancellationToken) => users.OwnNormalizedEmailAsync(cancellationToken);

    public async Task<IReadOnlySet<string>> KnownKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        (await db.Quotes.Where(q => q.ImportKey != null && keys.Contains(q.ImportKey)).Select(q => q.ImportKey!).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<string, ImportCustomer>> CustomersAsync(IReadOnlyCollection<string> titleKeys, CancellationToken cancellationToken) =>
        await db.Customers.Where(c => titleKeys.Contains(c.TitleKey))
            .ToDictionaryAsync(c => c.TitleKey, c => new ImportCustomer(c.Id, c.Title), StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

    public Task<IReadOnlyDictionary<string, Guid>> AssigneesAsync(IReadOnlyCollection<string> emails, CancellationToken cancellationToken) =>
        users.AssignableByEmailAsync(emails, cancellationToken);

    public void Add(IEnumerable<Quote> quotes, IEnumerable<EventLogEntry> events)
    {
        db.Quotes.AddRange(quotes);
        db.EventLog.AddRange(events);
    }
}
