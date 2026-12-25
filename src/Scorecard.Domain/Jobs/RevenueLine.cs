using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>
/// The part of a job's plan that falls in one month. Two lines may share a month (a split line keeps
/// its month, BR-13). Only a waiting line is edited; a collected one can only be undone (BR-14). Every
/// change goes through <see cref="Job"/>.
/// </summary>
public sealed class RevenueLine : ITenantOwned
{
    private RevenueLine()
    {
    }

    internal RevenueLine(Guid id, Guid tenantId, Guid jobId, Period period, Money amount, Guid? splitFromId = null)
    {
        Id = id;
        TenantId = tenantId;
        JobId = jobId;
        Period = period;
        Amount = amount;
        SplitFromId = splitFromId;
        Status = RevenueLineStatus.Waiting;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public Guid JobId { get; private set; }

    public Period Period { get; private set; }

    public Money Amount { get; private set; }

    public RevenueLineStatus Status { get; private set; }

    /// <summary>The day the money came in; its month carries the actual, not <see cref="Period"/> (BR-6).</summary>
    public DateOnly? CollectedOn { get; private set; }

    /// <summary>Who marked the line collected.</summary>
    public Guid? CollectedBy { get; private set; }

    public string? CollectionNote { get; private set; }

    /// <summary>The partly collected line this one is the remainder of (BR-13).</summary>
    public Guid? SplitFromId { get; private set; }

    public bool IsWaiting => Status == RevenueLineStatus.Waiting;

    /// <summary>BR-5: overdue is a waiting line of an active job whose month has passed; anything else is 0 days.</summary>
    public static int DaysOverdue(JobStatus job, RevenueLineStatus line, Period period, DateOnly today) =>
        job == JobStatus.Active && line == RevenueLineStatus.Waiting ? period.DaysPast(today) : 0;

    internal void Edit(Period period, Money amount)
    {
        if (!IsWaiting)
        {
            throw new InvalidOperationException("A collected line does not change (spec 0005, R-6).");
        }

        Period = period;
        Amount = amount;
    }

    internal void Collect(Money amount, DateOnly collectedOn, Guid collectedBy, string? note)
    {
        Amount = amount;
        Status = RevenueLineStatus.Collected;
        CollectedOn = collectedOn;
        CollectedBy = collectedBy;
        CollectionNote = note;
    }

    internal void UndoCollection()
    {
        Status = RevenueLineStatus.Waiting;
        CollectedOn = null;
        CollectedBy = null;
        CollectionNote = null;
    }
}
