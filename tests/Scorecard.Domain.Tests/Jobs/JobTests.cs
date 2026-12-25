using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Domain.Tests.Jobs;

/// <summary>Spec 0005 R-1, R-5…R-7: the job's state machine and its plan (BR-4, BR-12, BR-15).</summary>
public sealed class JobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Period December = new(2026, 12);

    [Fact]
    public void Open_TrimsTitle_AndBuildsThePlan()
    {
        var job = Installments(100_000m, 3);

        Assert.Equal(("İŞ-007", "Web Portalı", JobStatus.Active), (job.Number, job.Title, job.Status));
        Assert.Equal((AllocationKind.Installments, 3), (job.Allocation, job.InstallmentCount));
        Assert.Equal(new Money(100_000m), job.PlanTotal);
        Assert.Null(job.PlannedThrough);
    }

    [Theory]
    [InlineData(" ", 1, "title")]
    [InlineData("İş", 0, "amount")]
    [InlineData("İş", -1, "amount")]
    public void Open_InvalidTerms_Rejected(string title, int amount, string field)
    {
        var (job, error) = Job.Open(Guid.NewGuid(), Guid.NewGuid(), new JobNumber(1), Guid.NewGuid(), title, null, new Money(amount), RevenueAllocation.InOneMonth(December), December, Now);

        Assert.Null(job);
        Assert.Equal(field, error?.Field);
        Assert.Equal("title_too_long", Job.CheckTerms(new string('a', 201), new Money(1m), RevenueAllocation.InOneMonth(December), December)?.Code);
    }

    [Fact]
    public void Extend_AddsOnlyNewMonths()
    {
        var job = OpenEnded();
        Assert.Equal(13, job.Lines.Count);
        Assert.False(job.Extend(December, Now));

        // The owner drops March; the plan is extended by two months: March stays out.
        Assert.Null(job.EditPlan(Edits(job, l => l.Period != new Period(2027, 3)), Now));
        Assert.True(job.Extend(December.AddMonths(2), Now));

        Assert.Equal(14, job.Lines.Count);
        Assert.DoesNotContain(job.Lines, l => l.Period == new Period(2027, 3));
        Assert.Equal([new Period(2028, 1), new Period(2028, 2)], job.Lines.Select(l => l.Period).Order().TakeLast(2));
        Assert.Equal(new Period(2028, 2), job.PlannedThrough);
    }

    [Fact]
    public void Extend_BoundedOrClosedJob_DoesNothing()
    {
        var bounded = Installments(100_000m, 3);
        var cancelled = OpenEnded();
        Assert.Null(cancelled.Cancel(Now));

        Assert.False(bounded.Extend(December.AddMonths(6), Now));
        Assert.False(cancelled.Extend(December.AddMonths(6), Now));
    }

    [Fact]
    public void End_WithinHorizon_DropsLaterWaitingLines()
    {
        var job = OpenEnded();

        Assert.Null(job.End(new Period(2027, 3), December, Now));

        Assert.Equal([December, new Period(2027, 1), new Period(2027, 2), new Period(2027, 3)], job.Lines.Select(l => l.Period));
        Assert.Equal(new Period(2027, 3), job.EndMonth);
        Assert.False(job.Extend(December.AddMonths(6), Now));
        Assert.Equal(Job.AlreadyEnded, job.End(new Period(2027, 4), December, Now));
    }

    [Fact]
    public void End_BeyondHorizon_FillsToLastMonth()
    {
        var job = OpenEnded();

        Assert.Null(job.End(December.AddMonths(18), December, Now));

        Assert.Equal(Enumerable.Range(0, 19).Select(December.AddMonths), job.Lines.Select(l => l.Period).Order());
        Assert.All(job.Lines, l => Assert.Equal(new Money(40_000m), l.Amount));
    }

    [Fact]
    public void End_OutsideTheAllowedMonths_Rejected()
    {
        Assert.Equal("last_month_before_first", OpenEnded().End(new Period(2026, 11), December, Now)?.Code);
        Assert.Equal("last_month_too_late", OpenEnded().End(December.AddMonths(61), December, Now)?.Code);
        Assert.Null(OpenEnded().End(December.AddMonths(60), December, Now));
        Assert.Equal(Job.NotOpenEnded, Installments(100m, 2).End(December, December, Now));
    }

    [Theory]
    [InlineData("33333.33", "₺0,01 eksik")]
    [InlineData("33333.35", "₺0,01 fazla")]
    [InlineData("33000.00", "₺333,34 eksik")]
    public void EditPlan_OffByOneKurus_RejectedWithDifference(string lastAmount, string difference)
    {
        var job = Installments(100_000m, 3);
        var edits = Edits(job).ToList();
        edits[2] = edits[2] with { Amount = new Money(decimal.Parse(lastAmount, System.Globalization.CultureInfo.InvariantCulture)) };

        var error = job.EditPlan(edits, Now);

        Assert.Equal(("plan_total_mismatch", "lines"), (error?.Code, error?.Field));
        Assert.Contains(difference, error!.Message, StringComparison.Ordinal);
        Assert.Equal(new Money(33_333.34m), job.Lines[2].Amount);
        Assert.False(job.PlanEdited);
    }

    [Fact]
    public void EditPlan_EqualTotal_KeepsIds_AddsAndRemoves()
    {
        var job = Installments(100_000m, 3);
        var first = job.Lines[0].Id;

        var error = job.EditPlan([new(first, December, new Money(50_000.50m)), new(null, new Period(2027, 6), new Money(49_999.50m))], Now);

        Assert.Null(error);
        Assert.True(job.PlanEdited);
        Assert.Equal(2, job.Lines.Count);
        Assert.Equal((first, new Money(50_000.50m)), (job.Lines[0].Id, job.Lines[0].Amount));
        Assert.Equal(new Period(2027, 6), job.Lines[1].Period);
    }

    [Fact]
    public void EditPlan_OpenEnded_NeedsNoTotal()
    {
        var job = OpenEnded();

        Assert.Null(job.EditPlan([.. Edits(job).Select((e, i) => i == 0 ? e with { Amount = new Money(55_000m) } : e)], Now));

        Assert.Equal(new Money(55_000m), job.Lines[0].Amount);
    }

    [Fact]
    public void EditPlan_OpenEnded_LineBeyondThePlan_Rejected()
    {
        var job = OpenEnded();

        var error = job.EditPlan([.. Edits(job), new(null, December.AddMonths(13), new Money(1m))], Now);

        Assert.Equal(("month_beyond_plan", "lines[13].period"), (error?.Code, error?.Field));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void EditPlan_NonPositiveOrUnknownLine_Rejected(int amount)
    {
        var job = Installments(100_000m, 2);

        Assert.Equal("lines[1].amount", job.EditPlan([Edits(job).First(), new(null, December, new Money(amount))], Now)?.Field);
        Assert.Equal(Job.LineUnknown, job.EditPlan([new(Guid.NewGuid(), December, new Money(100_000m))], Now));
        var twice = Edits(job).First();
        Assert.Equal(Job.LineUnknown, job.EditPlan([twice, twice], Now));
    }

    [Fact]
    public void Complete_OnlyWithoutWaitingLines()
    {
        var job = OpenEnded();
        Assert.Null(job.End(December, December, Now));
        Assert.Equal(Job.HasWaitingLines, job.Complete(Now));

        Assert.Null(job.EditPlan([], Now));
        Assert.Null(job.Complete(Now));

        Assert.Equal((JobStatus.Completed, Now), (job.Status, job.ClosedAt));
    }

    [Fact]
    public void OpenEnded_NotEnded_CannotComplete()
    {
        var job = OpenEnded();
        Assert.Null(job.EditPlan([], Now));

        Assert.Equal(Job.MustEndFirst, job.Complete(Now));
    }

    [Fact]
    public void Cancelled_CountsNoWaitingLine_AndRefusesEverything()
    {
        var job = OpenEnded();

        Assert.Null(job.Cancel(Now));

        Assert.Equal((13, Money.Zero), (job.Lines.Count, job.PlanTotal));
        Assert.Equal(Job.Closed, job.Cancel(Now));
        Assert.Equal(Job.Closed, job.Complete(Now));
        Assert.Equal(Job.Closed, job.EditPlan([], Now));
        Assert.Equal(Job.Closed, job.End(December, December, Now));
    }

    private static IEnumerable<PlanLineEdit> Edits(Job job) => job.Lines.Select(l => new PlanLineEdit(l.Id, l.Period, l.Amount));

    private static IReadOnlyList<PlanLineEdit> Edits(Job job, Func<RevenueLine, bool> keep) =>
        [.. job.Lines.Where(keep).Select(l => new PlanLineEdit(l.Id, l.Period, l.Amount))];

    private static Job Installments(decimal amount, int count) =>
        Open(amount, RevenueAllocation.Create(AllocationKind.Installments, December, count, null).Allocation!);

    private static Job OpenEnded() =>
        Open(40_000m, RevenueAllocation.Create(AllocationKind.OpenEnded, December, null, null).Allocation!);

    private static Job Open(decimal amount, RevenueAllocation allocation)
    {
        var (job, error) = Job.Open(Guid.NewGuid(), Guid.NewGuid(), new JobNumber(7), Guid.NewGuid(), " Web Portalı ", null, new Money(amount), allocation, December, Now);
        Assert.Null(error);
        return job!;
    }
}
