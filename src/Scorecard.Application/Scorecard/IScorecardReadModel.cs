using Scorecard.Domain.Common;

namespace Scorecard.Application.Scorecard;

public sealed record AmountInPeriod(Period Period, Money Amount);

public sealed record ExpenseInPeriod(Period Period, string Category, Money Amount);

public sealed record OpenRevenueLine(string JobTitle, Period Period, Money Amount);

/// <summary>
/// The chain's sources for one tenant and period range. <c>OpenQuotes</c> holds the current amount of
/// every open quote of the organization, whatever the period and the caller's role (spec 0004 R-3).
/// Jobs, revenue lines, expenses and targets are empty until the specs that add them fill these in.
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
