using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// A customer's link to one quote (spec 0009, R-1): valid for 21 days unless it is revoked. A quote
/// has at most one link that is not revoked; the database enforces it.
/// </summary>
public sealed class QuoteApprovalLink : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(21);

    private QuoteApprovalLink() => KeyHash = string.Empty;

    public QuoteApprovalLink(Guid id, Guid tenantId, Guid quoteId, QuoteLinkKey key, Guid createdByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(key);
        Id = id;
        TenantId = tenantId;
        QuoteId = quoteId;
        KeyHash = key.Hash;
        CreatedByUserId = createdByUserId;
        CreatedAt = now;
        ExpiresAt = now + Lifetime;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid QuoteId { get; private set; }

    public string KeyHash { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Set by the approval, so that an approval and a revocation at the same moment collide (plan 0009, R-4).</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    public uint Version { get; private set; }

    public bool IsValid(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    public void MarkUsed(DateTimeOffset now) => UsedAt = now;
}
