using Scorecard.Domain.Common;

namespace Scorecard.Application.Scorecard;

public sealed record AmountInPeriod(Period Period, Money Amount);

public sealed record ExpenseInPeriod(Period Period, string Category, Money Amount);

/// <summary>A waiting line of an active job, whatever its month: overdue, due and future ones alike (spec 0006).</summary>
public sealed record OpenRevenueLine(string JobTitle, Period Period, Money Amount);

/// <summary>
/// The chain's sources for one tenant and period range. Targets are the month targets of spec 0007.
/// Collections are in the month the money came in (BR-6). <c>OpenQuotes</c> holds the current amount of
/// every open quote of the organization, whatever the period and the caller's role (spec 0004 R-3).
/// <c>OpenRevenueLines</c> is not cut to the range: an overdue line can be of any age. Expenses are empty
/// until the spec that adds them.
/// </summary>
public sealed record ScorecardSources(
    IReadOnlyList<AmountInPeriod> Targets,
    IReadOnlyList<AmountInPeriod> Collections,
    IReadOnlyList<ExpenseInPeriod> Expenses,
    IReadOnlyList<Money> OpenQuotes,
    IReadOnlyList<OpenRevenueLine> OpenRevenueLines);

public interface IScorecardReadModel
{
    Task<ScorecardSources> GetSourcesAsync(Period first, Period last, CancellationToken cancellationToken);
}
