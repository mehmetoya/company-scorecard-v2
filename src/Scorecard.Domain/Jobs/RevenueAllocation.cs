using Scorecard.Domain.Common;

namespace Scorecard.Domain.Jobs;

/// <summary>One month of a plan before it is a line.</summary>
public sealed record PlannedAmount(Period Period, Money Amount);

/// <summary>
/// The allocation templates (spec 0005 R-4, BR-12). A split rounds every line down to the kuruş and
/// adds the remainder to the last line, so the lines always sum to the amount. An open-ended
/// allocation repeats the amount every month up to <see cref="HorizonMonths"/> ahead (BR-15).
/// </summary>
public sealed record RevenueAllocation
{
    public const int MinInstallments = 2;
    public const int MaxMonths = 60;
    public const int HorizonMonths = 12;
    public const int LastYear = 2099;

    private RevenueAllocation(AllocationKind kind, Period firstMonth, int months)
    {
        Kind = kind;
        FirstMonth = firstMonth;
        Months = months;
    }

    public AllocationKind Kind { get; }

    public Period FirstMonth { get; }

    /// <summary>How many months the amount is split over; 0 for an open-ended allocation.</summary>
    public int Months { get; }

    /// <summary>The default (R-2): the whole amount in one month.</summary>
    public static RevenueAllocation InOneMonth(Period month) => new(AllocationKind.OneTime, month, 1);

    public static (RevenueAllocation? Allocation, DomainError? Error) Create(AllocationKind kind, Period firstMonth, int? installments, Period? lastMonth)
    {
        int months;
        switch (kind)
        {
            case AllocationKind.OneTime:
                months = 1;
                break;
            case AllocationKind.Installments:
                if (installments is null or < MinInstallments or > MaxMonths)
                {
                    return (null, new DomainError("installments_out_of_range", "Taksit sayısı 2 ile 60 arasında olmalı.", "installments"));
                }

                months = installments.Value;
                break;
            case AllocationKind.Monthly:
                if (lastMonth is null)
                {
                    return (null, new DomainError("last_month_required", "Son ayı seçin.", "lastMonth"));
                }

                if (lastMonth < firstMonth)
                {
                    return (null, new DomainError("last_month_before_first", "Son ay ilk aydan önce olamaz.", "lastMonth"));
                }

                months = firstMonth.MonthsUntil(lastMonth.Value) + 1;
                if (months > MaxMonths)
                {
                    return (null, new DomainError("too_many_months", "Plan en çok 60 ay olabilir.", "lastMonth"));
                }

                break;
            case AllocationKind.OpenEnded:
                months = 0;
                break;
            default:
                return (null, new DomainError("allocation_required", "Dağıtım seçin.", "kind"));
        }

        return firstMonth.Year > LastYear || firstMonth.AddMonths(Math.Max(months, 1) - 1).Year > LastYear
            ? (null, new DomainError("month_out_of_range", "Plan 2000 ile 2099 arasında olmalı.", "firstMonth"))
            : (new RevenueAllocation(kind, firstMonth, months), null);
    }

    /// <summary>The plan's lines for an amount, or the reason it cannot be planned like this.</summary>
    public (IReadOnlyList<PlannedAmount> Lines, DomainError? Error) Plan(Money amount, Period currentMonth)
    {
        if (Kind == AllocationKind.OpenEnded)
        {
            var horizon = currentMonth.AddMonths(HorizonMonths);
            return FirstMonth > horizon
                ? ([], new DomainError("first_month_beyond_horizon", "Süresiz işin ilk ayı en çok 12 ay ileride olabilir.", "firstMonth"))
                : ([.. Enumerable.Range(0, FirstMonth.MonthsUntil(horizon) + 1).Select(i => new PlannedAmount(FirstMonth.AddMonths(i), amount))], null);
        }

        var each = new Money(decimal.Truncate(amount.Amount * 100m / Months) / 100m);
        if (each <= Money.Zero)
        {
            return ([], new DomainError("amount_too_small", "Tutar bu kadar aya bölünemeyecek kadar küçük.", "amount"));
        }

        var last = new Money(amount.Amount - (each.Amount * (Months - 1)));
        return ([.. Enumerable.Range(0, Months).Select(i => new PlannedAmount(FirstMonth.AddMonths(i), i == Months - 1 ? last : each))], null);
    }
}
