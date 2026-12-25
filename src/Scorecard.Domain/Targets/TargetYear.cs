using Scorecard.Domain.Common;

namespace Scorecard.Domain.Targets;

/// <summary>One changed value; <see cref="CellId"/> is the month's or the quarter's own id. Null means "no target".</summary>
public sealed record TargetChange(Guid CellId, Money? Before, Money? After);

/// <summary>
/// The targets of one fiscal year (BR-7, spec 0007): twelve months and four optional quarters typed
/// by hand. Quarter and year totals are always the sum of the months. The cells exist from the
/// start and are emptied, never removed, so every history entry keeps the cell it is about.
/// </summary>
public sealed class TargetYear : ITenantOwned
{
    public const int MonthCount = 12;
    public const int QuarterCount = 4;

    private readonly List<MonthTarget> months = [];
    private readonly List<QuarterTarget> quarters = [];

    private TargetYear()
    {
    }

    public TargetYear(Guid tenantId, int fiscalYear, int fiscalYearStartMonth, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        TenantId = tenantId;
        FiscalYear = fiscalYear;
        UpdatedAt = now;
        foreach (var quarter in FiscalQuarter.OfYear(fiscalYear, fiscalYearStartMonth))
        {
            quarters.Add(new QuarterTarget(Guid.CreateVersion7(now), tenantId, Id, quarter.Quarter));
            months.AddRange(Enumerable.Range(0, 3).Select(i => new MonthTarget(Guid.CreateVersion7(now), tenantId, Id, quarter.FirstMonth.AddMonths(i))));
        }
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public int FiscalYear { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The database's row version (R-6).</summary>
    public uint Version { get; private set; }

    /// <summary>In fiscal order: the first is the fiscal year's first month.</summary>
    public IReadOnlyList<MonthTarget> Months => [.. months.OrderBy(m => m.Period)];

    public IReadOnlyList<QuarterTarget> Quarters => [.. quarters.OrderBy(q => q.Quarter)];

    /// <summary>The sum of all months that have a target; null when none has (R-2).</summary>
    public Money? Total => Sum(months);

    /// <summary>The sum of the quarter's months that have a target; null when none has (R-2).</summary>
    public Money? QuarterTotal(int quarter) => Sum(Months.Skip((quarter - 1) * 3).Take(3));

    /// <summary>How far the quarter typed by hand is from the sum of its months; null when equal or not typed (R-3).</summary>
    public Money? QuarterDifference(int quarter)
    {
        if (quarters.Single(q => q.Quarter == quarter).Amount is not { } manual)
        {
            return null;
        }

        var difference = manual - (QuarterTotal(quarter) ?? Money.Zero);
        return difference == Money.Zero ? null : difference;
    }

    /// <summary>Replaces every value, in fiscal order, and returns only what really changed (R-4).</summary>
    public IReadOnlyList<TargetChange> Set(IReadOnlyList<Money?> monthAmounts, IReadOnlyList<Money?> quarterAmounts, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(monthAmounts);
        ArgumentNullException.ThrowIfNull(quarterAmounts);
        ArgumentOutOfRangeException.ThrowIfNotEqual(monthAmounts.Count, MonthCount);
        ArgumentOutOfRangeException.ThrowIfNotEqual(quarterAmounts.Count, QuarterCount);
        if (monthAmounts.Concat(quarterAmounts).Any(a => a < Money.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(monthAmounts), "A target is never negative.");
        }

        var changes = new List<TargetChange>();
        foreach (var (month, amount) in Months.Zip(monthAmounts).Where(c => c.First.Amount != c.Second))
        {
            changes.Add(new TargetChange(month.Id, month.Amount, amount));
            month.Amount = amount;
        }

        foreach (var (quarter, amount) in Quarters.Zip(quarterAmounts).Where(c => c.First.Amount != c.Second))
        {
            changes.Add(new TargetChange(quarter.Id, quarter.Amount, amount));
            quarter.Amount = amount;
        }

        if (changes.Count > 0)
        {
            UpdatedAt = now;
        }

        return changes;
    }

    private static Money? Sum(IEnumerable<MonthTarget> cells)
    {
        var amounts = cells.Where(m => m.Amount is not null).Select(m => m.Amount!.Value).ToList();
        return amounts.Count == 0 ? null : Money.Sum(amounts);
    }
}
