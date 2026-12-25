using Scorecard.Domain.Common;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>The last job sequence handed out per organization; the year plays no part (spec 0005, R-1).</summary>
public sealed class JobSequence : ITenantOwned
{
    public Guid TenantId { get; set; }

    public int Last { get; set; }
}
