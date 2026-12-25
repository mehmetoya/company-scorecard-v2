using Microsoft.EntityFrameworkCore;
using Scorecard.Domain.Quotes;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>
/// The only read outside the tenant filter (docs/architecture.md, rule 4): a link by the hash of its
/// key, because the tenant is not known before it is found. A valid link names the request's tenant;
/// everything after it goes through the filter again.
/// </summary>
internal sealed class PublicLinkLookup(ScorecardDbContext db, LinkTenant tenant)
{
    /// <summary>Null for an unknown, expired or revoked key alike (spec 0009, R-6).</summary>
    public async Task<QuoteApprovalLink?> FindValidAsync(QuoteLinkKey key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        var hash = key.Hash;
        var link = await db.QuoteApprovalLinks.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.KeyHash == hash, cancellationToken).ConfigureAwait(false);
        if (link is null || !link.IsValid(now))
        {
            return null;
        }

        tenant.Resolve(link.TenantId);
        return link;
    }
}
