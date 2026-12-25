using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>
/// The part of a job's plan that falls in one month. Two lines may share a month (a split line keeps
/// its month, BR-13). Only a waiting line changes, and only through <see cref="Job"/>.
/// </summary>
public sealed class RevenueLine : ITenantOwned
{
    private RevenueLine()
    {
    }

    internal RevenueLine(Guid id, Guid tenantId, Guid jobId, Period period, Money amount)
    {
        Id = id;
        TenantId = tenantId;
        JobId = jobId;
        Period = period;
        Amount = amount;
        Status = RevenueLineStatus.Waiting;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid JobId { get; private set; }

    public Period Period { get; private set; }

    public Money Amount { get; private set; }

    public RevenueLineStatus Status { get; private set; }

    public bool IsWaiting => Status == RevenueLineStatus.Waiting;

    internal void Edit(Period period, Money amount)
    {
        if (!IsWaiting)
        {
            throw new InvalidOperationException("A collected line does not change (spec 0005, R-6).");
        }

        Period = period;
        Amount = amount;
    }
}
