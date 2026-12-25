using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// One version of a quote: R0, R1, … (BR-1). A revision that has been sent never changes; only the
/// newest, unsent one is edited, through <see cref="Quote"/>.
/// </summary>
public sealed class QuoteRevision : ITenantOwned
{
    private QuoteRevision()
    {
    }

    internal QuoteRevision(Guid id, Guid tenantId, Guid quoteId, int number, Money amount, DateOnly validUntil, string? scopeNote, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        QuoteId = quoteId;
        Number = number;
        Amount = amount;
        ValidUntil = validUntil;
        ScopeNote = scopeNote;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid QuoteId { get; private set; }

    /// <summary>0 for R0, 1 for R1, …</summary>
    public int Number { get; private set; }

    public Money Amount { get; private set; }

    public DateOnly ValidUntil { get; private set; }

    public string? ScopeNote { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public bool IsSent => SentAt is not null;

    internal void Edit(Money amount, DateOnly validUntil, string? scopeNote)
    {
        if (IsSent)
        {
            throw new InvalidOperationException("A sent revision never changes (BR-1).");
        }

        Amount = amount;
        ValidUntil = validUntil;
        ScopeNote = scopeNote;
    }

    internal void MarkSent(DateTimeOffset at) => SentAt = at;
}
