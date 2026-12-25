using Scorecard.Domain.Common;

namespace Scorecard.Infrastructure.Persistence;

/// <summary>The last quote sequence handed out per organization and year (plan 0003, R-2).</summary>
public sealed class QuoteSequence : ITenantOwned
{
    public Guid TenantId { get; set; }

    public int Year { get; set; }

    public int Last { get; set; }
}
