using Scorecard.Domain.Common;

namespace Scorecard.Domain.Targets;

/// <summary>One month's target of collected revenue. Null means "no target", which is not zero (spec 0007, R-1).</summary>
public sealed class MonthTarget : ITenantOwned
{
    private MonthTarget()
    {
    }

    internal MonthTarget(Guid id, Guid tenantId, Guid targetYearId, Period period)
    {
        Id = id;
        TenantId = tenantId;
        TargetYearId = targetYearId;
        Period = period;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid TargetYearId { get; private set; }

    public Period Period { get; private set; }

    public Money? Amount { get; internal set; }
}
