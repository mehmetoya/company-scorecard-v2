using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Domain.Tests.Jobs;

/// <summary>Spec 0005 R-4 (AC-3), BR-12: every split sums to the contract amount, to the kuruş.</summary>
public sealed class RevenueAllocationTests
{
    private static readonly Period December = new(2026, 12);

    [Fact]
    public void Installments_RoundDown_RemainderOnLast()
    {
        var (allocation, error) = RevenueAllocation.Create(AllocationKind.Installments, December, 3, null);

        var (lines, planError) = allocation!.Plan(new Money(100_000m), December);

        Assert.Null(error);
        Assert.Null(planError);
        Assert.Equal(
            [
                new PlannedAmount(new Period(2026, 12), new Money(33_333.33m)),
                new PlannedAmount(new Period(2027, 1), new Money(33_333.33m)),
                new PlannedAmount(new Period(2027, 2), new Money(33_333.34m)),
            ],
            lines);
    }

    [Theory]
    [InlineData("100000")]
    [InlineData("720000")]
    [InlineData("0.60")]
    [InlineData("99999.99")]
    [InlineData("999999999999.99")]
    public void EveryFiniteTemplate_SumsToContract(string amountText)
    {
        var amount = new Money(decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture));
        List<RevenueAllocation> allocations = [RevenueAllocation.InOneMonth(December)];
        for (var n = 2; n <= 60; n++)
        {
            allocations.Add(RevenueAllocation.Create(AllocationKind.Installments, December, n, null).Allocation!);
            allocations.Add(RevenueAllocation.Create(AllocationKind.Monthly, December, null, December.AddMonths(n - 1)).Allocation!);
        }

        foreach (var allocation in allocations)
        {
            var (lines, error) = allocation.Plan(amount, December);

            Assert.Null(error);
            Assert.Equal(allocation.Months, lines.Count);
            Assert.Equal(amount, Money.Sum(lines.Select(l => l.Amount)));
            Assert.All(lines, l => Assert.True(l.Amount > Money.Zero));
            Assert.Equal(Enumerable.Range(0, allocation.Months).Select(December.AddMonths), lines.Select(l => l.Period));
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Installments_Bounds(int? count, bool accepted)
    {
        var (allocation, error) = RevenueAllocation.Create(AllocationKind.Installments, December, count, null);

        Assert.Equal(accepted, allocation is not null);
        Assert.Equal(accepted ? null : "installments", error?.Field);
    }

    [Fact]
    public void Monthly_LastBeforeFirst_Rejected()
    {
        Assert.Equal("last_month_before_first", RevenueAllocation.Create(AllocationKind.Monthly, December, null, new Period(2026, 11)).Error?.Code);
        Assert.Equal("last_month_required", RevenueAllocation.Create(AllocationKind.Monthly, December, null, null).Error?.Code);
        Assert.Equal(1, RevenueAllocation.Create(AllocationKind.Monthly, December, null, December).Allocation?.Months);
    }

    [Fact]
    public void Monthly_Over60Months_Rejected()
    {
        Assert.Equal(60, RevenueAllocation.Create(AllocationKind.Monthly, December, null, December.AddMonths(59)).Allocation?.Months);
        Assert.Equal("too_many_months", RevenueAllocation.Create(AllocationKind.Monthly, December, null, December.AddMonths(60)).Error?.Code);
    }

    [Fact]
    public void AmountTooSmallToSplit_Rejected()
    {
        var allocation = RevenueAllocation.Create(AllocationKind.Installments, December, 3, null).Allocation!;

        Assert.Equal("amount_too_small", allocation.Plan(new Money(0.02m), December).Error?.Code);
        Assert.Null(allocation.Plan(new Money(0.03m), December).Error);
    }

    [Fact]
    public void Plan_BeyondYear2099_Rejected()
    {
        Assert.Equal("month_out_of_range", RevenueAllocation.Create(AllocationKind.Installments, new Period(2099, 12), 2, null).Error?.Code);
        Assert.Equal("month_out_of_range", RevenueAllocation.Create(AllocationKind.OneTime, new Period(9999, 12), null, null).Error?.Code);
        Assert.Null(RevenueAllocation.Create(AllocationKind.OneTime, new Period(2099, 12), null, null).Error);
    }

    [Fact]
    public void OpenEnded_RepeatsTheAmount_ThroughTwelveMonthsAhead()
    {
        var allocation = RevenueAllocation.Create(AllocationKind.OpenEnded, new Period(2026, 11), null, null).Allocation!;

        var (lines, _) = allocation.Plan(new Money(40_000m), December);

        Assert.Equal(14, lines.Count);
        Assert.Equal(new Period(2027, 12), lines[^1].Period);
        Assert.All(lines, l => Assert.Equal(new Money(40_000m), l.Amount));
    }

    [Fact]
    public void OpenEnded_FirstMonthBeyondHorizon_Rejected()
    {
        var beyond = RevenueAllocation.Create(AllocationKind.OpenEnded, December.AddMonths(13), null, null).Allocation!;

        Assert.Equal("firstMonth", beyond.Plan(new Money(1m), December).Error?.Field);
    }
}
