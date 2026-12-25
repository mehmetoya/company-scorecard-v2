using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// The customer's order confirmation (BR-16, spec 0009 R-7): which revision and amount, by whom, when
/// and from where. Append-only (BR-10): no setter, and the database refuses UPDATE and DELETE.
/// </summary>
public sealed class QuoteApproval : ITenantOwned
{
    public const int NameMaxLength = 200;

    private QuoteApproval()
    {
        ApproverName = string.Empty;
        IpAddress = string.Empty;
    }

    public QuoteApproval(Guid id, Quote quote, Guid linkId, string approverName, string ipAddress, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentException.ThrowIfNullOrWhiteSpace(approverName);
        ArgumentException.ThrowIfNullOrWhiteSpace(ipAddress);
        Id = id;
        TenantId = quote.TenantId;
        QuoteId = quote.Id;
        LinkId = linkId;
        RevisionNumber = quote.Current.Number;
        Amount = quote.Current.Amount;
        ApproverName = approverName.Trim();
        IpAddress = ipAddress;
        ApprovedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid QuoteId { get; private set; }

    public Guid LinkId { get; private set; }

    public int RevisionNumber { get; private set; }

    public Money Amount { get; private set; }

    public string ApproverName { get; private set; }

    public string IpAddress { get; private set; }

    public DateTimeOffset ApprovedAt { get; private set; }
}
