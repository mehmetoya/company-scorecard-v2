using Scorecard.Domain.Common;

namespace Scorecard.Domain.Targets;

/// <summary>How much of a target was collected (spec 0007, R-7).</summary>
public static class Attainment
{
    /// <summary>A whole percent, half rounded up; it may exceed 100. Null when the target is missing or zero.</summary>
    public static long? Percent(Money? target, Money actual) =>
        target is not { Amount: > 0m } t ? null : (long)decimal.Round(actual.Amount * 100m / t.Amount, 0, MidpointRounding.AwayFromZero);
}
