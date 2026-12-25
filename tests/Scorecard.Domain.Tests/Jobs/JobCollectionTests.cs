using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Domain.Tests.Jobs;

/// <summary>Spec 0006 R-1, R-2, R-5: collecting a line, splitting it and undoing it (BR-6, BR-13, BR-14).</summary>
public sealed class JobCollectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly Period December = new(2026, 12);
    private static readonly Guid Finance = Guid.NewGuid();

    [Fact]
    public void Collect_WholeLine_IsCollected()
    {
        var job = Open(10_000m);
        var line = job.Lines[0];

        Assert.Null(job.Collect(line.Id, new CollectionEntry(Today, new Money(10_000m), "  Havale "), Finance, Today, Now.AddHours(1)));

        Assert.Same(line, Assert.Single(job.Lines));
        Assert.Equal((RevenueLineStatus.Collected, new Money(10_000m), December), (line.Status, line.Amount, line.Period));
        Assert.Equal((Today, Finance, "Havale"), (line.CollectedOn, line.CollectedBy, line.CollectionNote));
        Assert.Equal(Now.AddHours(1), job.UpdatedAt);
        Assert.Equal(Job.LineCollected, job.Collect(line.Id, Entry(1m), Finance, Today, Now));
        Assert.Null(job.Complete(Now));
    }

    [Fact]
    public void Collect_Part_SplitsTheLine_TotalUnchanged()
    {
        var job = Open(10_000m);
        var line = job.Lines[0];

        Assert.Null(job.Collect(line.Id, Entry(4_000.50m), Finance, Today, Now));

        Assert.Equal(2, job.Lines.Count);
        var rest = job.Lines.Single(l => l.Id != line.Id);
        Assert.Equal((RevenueLineStatus.Collected, new Money(4_000.50m), null), (line.Status, line.Amount, line.SplitFromId));
        Assert.Equal((RevenueLineStatus.Waiting, new Money(5_999.50m), line.Id, line.Period), (rest.Status, rest.Amount, rest.SplitFromId, rest.Period));
        Assert.Equal((null, null, null), (rest.CollectedOn, rest.CollectedBy, rest.CollectionNote));
        Assert.Equal((job.TenantId, job.Id), (rest.TenantId, rest.JobId));
        Assert.Equal(job.ContractAmount, job.PlanTotal);
        Assert.False(job.PlanEdited);
    }

    [Fact]
    public void Collect_RemainderAgain_LinksToItsLine()
    {
        var job = Open(100m);
        var first = job.Lines[0];
        Assert.Null(job.Collect(first.Id, Entry(33.33m), Finance, Today, Now));
        var second = job.Lines.Single(l => l.IsWaiting);

        Assert.Null(job.Collect(second.Id, Entry(33.33m), Finance, Today, Now));
        var third = job.Lines.Single(l => l.IsWaiting);

        Assert.Equal((new Money(33.34m), second.Id), (third.Amount, third.SplitFromId));
        Assert.Equal(new Money(100m), job.PlanTotal);
    }

    [Theory]
    [InlineData("2026-12-21", "1", "collectedOn")]
    [InlineData("1999-12-31", "1", "collectedOn")]
    [InlineData("2026-12-20", "10000.01", "amount")]
    [InlineData("2026-12-20", "0", "amount")]
    [InlineData("2026-12-20", "-1", "amount")]
    public void Collect_InvalidAmountOrDate_Rejected(string on, string amount, string field)
    {
        var job = Open(10_000m);
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        var error = job.Collect(job.Lines[0].Id, new CollectionEntry(DateOnly.Parse(on, culture), new Money(decimal.Parse(amount, culture)), null), Finance, Today, Now);

        Assert.Equal(field, error?.Field);
        Assert.True(Assert.Single(job.Lines).IsWaiting);
    }

    [Fact]
    public void Collect_NoteOver500_OrUnknownLine_Rejected()
    {
        var job = Open(10m);

        Assert.Equal("note", job.Collect(job.Lines[0].Id, new CollectionEntry(Today, new Money(10m), new string('a', 501)), Finance, Today, Now)?.Field);
        Assert.Equal(Job.LineUnknown, job.Collect(Guid.NewGuid(), Entry(1m), Finance, Today, Now));
        Assert.Null(job.Collect(job.Lines[0].Id, new CollectionEntry(Today, new Money(10m), new string('a', 500)), Finance, Today, Now));
    }

    [Fact]
    public void Undo_WaitsAgain_KeepsTheSplit()
    {
        var job = Open(10_000m);
        var line = job.Lines[0];
        Assert.Null(job.Collect(line.Id, new CollectionEntry(Today.AddDays(-40), new Money(4_000.50m), "Havale"), Finance, Today, Now));

        Assert.Null(job.UndoCollection(line.Id, Now.AddHours(1)));

        Assert.Equal([new Money(4_000.50m), new Money(5_999.50m)], job.Lines.Select(l => l.Amount).Order());
        Assert.All(job.Lines, l => Assert.True(l.IsWaiting));
        Assert.Equal((null, null, null), (line.CollectedOn, line.CollectedBy, line.CollectionNote));
        Assert.Equal((job.ContractAmount, Now.AddHours(1)), (job.PlanTotal, job.UpdatedAt));
        Assert.Equal(Job.LineNotCollected, job.UndoCollection(line.Id, Now));
        Assert.Equal(Job.LineUnknown, job.UndoCollection(Guid.NewGuid(), Now));
    }

    [Fact]
    public void ClosedJob_RefusesCollectAndUndo()
    {
        var completed = Open(10m);
        Assert.Null(completed.Collect(completed.Lines[0].Id, Entry(10m), Finance, Today, Now));
        Assert.Null(completed.Complete(Now));
        var cancelled = Open(10m);
        Assert.Null(cancelled.Collect(cancelled.Lines[0].Id, Entry(4m), Finance, Today, Now));
        Assert.Null(cancelled.Cancel(Now));

        Assert.Equal(Job.Closed, completed.UndoCollection(completed.Lines[0].Id, Now));
        Assert.Equal(Job.Closed, cancelled.UndoCollection(cancelled.Lines[0].Id, Now));
        Assert.Equal(Job.Closed, cancelled.Collect(cancelled.Lines[1].Id, Entry(1m), Finance, Today, Now));
        Assert.Equal(new Money(4m), cancelled.PlanTotal);
    }

    private static CollectionEntry Entry(decimal amount) => new(Today, new Money(amount), null);

    private static Job Open(decimal amount)
    {
        var (job, error) = Job.Open(Guid.NewGuid(), Guid.NewGuid(), new JobNumber(5), Guid.NewGuid(), "Saha Veri Toplama", null, new Money(amount), RevenueAllocation.InOneMonth(December), December, Now);
        Assert.Null(error);
        return job!;
    }
}
