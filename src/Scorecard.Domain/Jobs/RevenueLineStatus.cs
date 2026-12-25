namespace Scorecard.Domain.Jobs;

/// <summary>BEKLİYOR → TAHSİL_EDİLDİ. Overdue is computed, not a status (BR-5).</summary>
public enum RevenueLineStatus
{
    Waiting = 1,
    Collected = 2,
}
