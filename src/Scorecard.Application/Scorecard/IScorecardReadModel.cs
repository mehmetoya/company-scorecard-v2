using Scorecard.Domain.Common;

namespace Scorecard.Application.Scorecard;

public sealed record AmountInPeriod(Period Period, Money Amount);

public sealed record ExpenseInPeriod(Period Period, string Category, Money Amount);

/// <summary>A waiting line of an active job, whatever its month: overdue, due and future ones alike (spec 0006).</summary>
public sealed record OpenRevenueLine(string JobTitle, Period Period, Money Amount);

/// <summary>
/// The chain's sources for one tenant and period range. Collections are in the month the money came in
/// (BR-6). <c>OpenRevenueLines</c> is not cut to the range: an overdue line can be of any age. The lists
/// whose spec has not shipped yet are empty.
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
