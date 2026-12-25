namespace Scorecard.Domain.Quotes;

/// <summary>BR-3: a lost quote carries one of these.</summary>
public enum LossReason
{
    Price = 1,
    Competitor = 2,
    Timing = 3,
    Other = 4,
}
