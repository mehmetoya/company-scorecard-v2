using Scorecard.Domain.Common;
using Scorecard.Domain.Expenses;
using Scorecard.Domain.Projections;

namespace Scorecard.Application.Scorecard;

/// <summary>Active jobs' waiting lines (every month), and the expenses that may count in the projected months.</summary>
public sealed record ProjectionSources(IReadOnlyList<ExpectedIncome> Waiting, IReadOnlyList<Expense> Expenses);

public interface IProjectionReadModel
{
    /// <summary>Fills the open-ended plans up to the horizon first, so the last projected month is there too.</summary>
    Task<ProjectionSources> GetSourcesAsync(Period currentMonth, DateTimeOffset now, CancellationToken cancellationToken);
}
