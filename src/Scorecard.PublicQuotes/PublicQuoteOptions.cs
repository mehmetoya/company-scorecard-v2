namespace Scorecard.PublicQuotes;

/// <summary>
/// Limits of the public endpoints (spec 0009, R-8; docs/security.md), calibrated with the pilot (B-7).
/// </summary>
public sealed class PublicQuoteOptions
{
    public const string Section = "PublicQuotes";

    /// <summary>Requests per client IP.</summary>
    public int IpPermitLimit { get; set; } = 20;

    public TimeSpan IpWindow { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Requests per key, approvals included.</summary>
    public int KeyPermitLimit { get; set; } = 200;

    public TimeSpan KeyWindow { get; set; } = TimeSpan.FromDays(1);

    /// <summary>Approval attempts per key.</summary>
    public int ApprovalPermitLimit { get; set; } = 5;

    public TimeSpan ApprovalWindow { get; set; } = TimeSpan.FromHours(1);
}
