using Scorecard.Domain.Common;

namespace Scorecard.Domain.Targets;

/// <summary>
/// The optional quarter target typed by hand (spec 0007, R-3). It is only compared with the sum of
/// the months; the scorecard never uses it (BR-7).
/// </summary>
public sealed class QuarterTarget : ITenantOwned
{
    private QuarterTarget()
    {
    }

    internal QuarterTarget(Guid id, Guid tenantId, Guid targetYearId, int quarter)
    {
        Id = id;
        TenantId = tenantId;
        TargetYearId = targetYearId;
        Quarter = quarter;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid TargetYearId { get; private set; }

    /// <summary>1…4 within the fiscal year.</summary>
    public int Quarter { get; private set; }

    public Money? Amount { get; internal set; }
}
