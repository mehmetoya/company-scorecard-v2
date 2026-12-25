using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Projections;

namespace Scorecard.Application.Scorecard;

public sealed record ProjectionMonth(string Period, Money Income, Money Expense, Money OneTimeExpense, Money Net, Money CumulativeNet);

/// <summary>What waits after the projected months; the months are null when nothing does.</summary>
public sealed record ProjectionBeyond(Money Amount, string? FirstMonth, string? LastMonth);

/// <summary>
/// The 12-month projection as every role reads it: totals only. No expense description or job title,
/// since Sales and Viewer do not see expenses (spec 0008, R-7).
/// </summary>
public sealed record ProjectionSummary(
    IReadOnlyList<ProjectionMonth> Months, Money TotalIncome, Money TotalExpense, Money TotalNet, ProjectionBeyond Beyond, Money Overdue, int OverdueCount);

[AllowRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
public sealed record GetProjectionQuery : IQuery<Result<ProjectionSummary>>;

public sealed class GetProjectionQueryHandler(ICurrentOrganization organization, IProjectionReadModel readModel, TimeProvider clock)
    : IQueryHandler<GetProjectionQuery, Result<ProjectionSummary>>
{
    public async ValueTask<Result<ProjectionSummary>> Handle(GetProjectionQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        if (now is null)
        {
            return Result<ProjectionSummary>.Fail(new AppError(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı."));
        }

        var sources = await readModel.GetSourcesAsync(now.Month, now.Instant, cancellationToken).ConfigureAwait(false);
        var projection = CashProjection.Build(now.Month, sources.Waiting, sources.Expenses);
        return Result<ProjectionSummary>.Ok(new ProjectionSummary(
            [.. projection.Months.Select(m => new ProjectionMonth(m.Period.ToString(), m.Income, m.Expense, m.OneTimeExpense, m.Net, m.CumulativeNet))],
            projection.TotalIncome,
            projection.TotalExpense,
            projection.TotalNet,
            new ProjectionBeyond(projection.Beyond.Amount, projection.Beyond.FirstMonth?.ToString(), projection.Beyond.LastMonth?.ToString()),
            projection.Overdue,
            projection.OverdueCount));
    }
}
