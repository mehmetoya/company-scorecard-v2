using Scorecard.Domain.Common;

namespace Scorecard.Application.Scorecard;

public sealed record AmountInPeriod(Period Period, Money Amount);

public sealed record ExpenseInPeriod(Period Period, string Category, Money Amount);

public sealed record OpenRevenueLine(string JobTitle, Period Period, Money Amount);

/// <summary>
/// The chain's sources for one tenant and period range. Targets are the month targets of spec 0007;
/// a source whose spec has not shipped yet is empty, and the spec that adds it fills it in.
/// </summary>
public sealed record ScorecardSources(
    IReadOnlyList<AmountInPeriod> Targets,
    IReadOnlyList<AmountInPeriod> Collections,
    IReadOnlyList<ExpenseInPeriod> Expenses,
    IReadOnlyList<AmountInPeriod> OpenQuotes,
    IReadOnlyList<OpenRevenueLine> OpenRevenueLines);

public interface IScorecardReadModel
{
    Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken);
}
