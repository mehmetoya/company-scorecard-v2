using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Targets;

namespace Scorecard.Application.Scorecard;

public sealed record MonthPoint(string Period, Money? Target, Money Actual);

public sealed record OverdueItem(string JobTitle, string Period, Money Amount, int DaysOverdue);

public sealed record ExpenseShare(string Category, Money Amount);

/// <summary>The computed scorecard (BR-8): never stored, always derived from the tenant's own data.</summary>
public sealed record ScorecardSummary(
    string OrganizationName,
    string QuarterLabel,
    string Month,
    Money? QuarterTarget,
    Money QuarterActual,
    long? QuarterPercent,
    Money OpenPipeline,
    int OpenQuoteCount,
    Money MonthIncome,
    Money MonthExpense,
    Money MonthNet,
    Money Overdue,
    int OverdueCount,
    IReadOnlyList<MonthPoint> LastSixMonths,
    IReadOnlyList<OverdueItem> OverdueItems,
    IReadOnlyList<ExpenseShare> ExpenseBreakdown);

[AllowRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
public sealed record GetScorecardQuery : IQuery<Result<ScorecardSummary>>;

public sealed class GetScorecardQueryHandler(ICurrentOrganization currentOrganization, IScorecardReadModel readModel, TimeProvider clock)
    : IQueryHandler<GetScorecardQuery, Result<ScorecardSummary>>
{
    public async ValueTask<Result<ScorecardSummary>> Handle(GetScorecardQuery query, CancellationToken cancellationToken)
    {
        var organization = await currentOrganization.GetAsync(cancellationToken).ConfigureAwait(false);
        if (organization is null)
        {
            return Result<ScorecardSummary>.Fail(new AppError(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı."));
        }

        var now = OrganizationNow.Of(clock, organization.TimeZone);
        var month = now.Month;
        var quarter = FiscalQuarter.Containing(month, organization.FiscalYearStartMonth);
        var firstOfSix = month.AddMonths(-5);
        var sources = await readModel.GetSourcesAsync(firstOfSix, quarter.LastMonth > month ? quarter.LastMonth : month, cancellationToken).ConfigureAwait(false);

        var targets = sources.Targets.ToDictionary(t => t.Period, t => t.Amount);
        Money? quarterTarget = targets.Count == 0 || !EachMonth(quarter.FirstMonth, quarter.LastMonth).Any(targets.ContainsKey)
            ? null
            : Money.Sum(EachMonth(quarter.FirstMonth, quarter.LastMonth).Where(targets.ContainsKey).Select(p => targets[p]));
        var quarterActual = Money.Sum(sources.Collections.Where(c => quarter.Contains(c.Period)).Select(c => c.Amount));
        var monthIncome = Money.Sum(sources.Collections.Where(c => c.Period == month).Select(c => c.Amount));
        var monthExpense = Money.Sum(sources.Expenses.Where(e => e.Period == month).Select(e => e.Amount));
        var overdue = sources.OpenRevenueLines.Where(l => l.Period.DaysPast(now.Today) > 0).OrderBy(l => l.Period).ToList();

        var series = EachMonth(firstOfSix, month)
            .Select(p => new MonthPoint(
                p.ToString(),
                targets.TryGetValue(p, out var t) ? t : null,
                Money.Sum(sources.Collections.Where(c => c.Period == p).Select(c => c.Amount))))
            .ToList();

        return Result<ScorecardSummary>.Ok(new ScorecardSummary(
            organization.Name,
            quarter.ToString(),
            month.ToString(),
            quarterTarget,
            quarterActual,
            Attainment.Percent(quarterTarget, quarterActual),
            Money.Sum(sources.OpenQuotes),
            sources.OpenQuotes.Count,
            monthIncome,
            monthExpense,
            monthIncome - monthExpense,
            Money.Sum(overdue.Select(l => l.Amount)),
            overdue.Count,
            series,
            [.. overdue.Select(l => new OverdueItem(l.JobTitle, l.Period.ToString(), l.Amount, l.Period.DaysPast(now.Today)))],
            [.. sources.Expenses.Where(e => e.Period == month).GroupBy(e => e.Category, StringComparer.Ordinal)
                .Select(g => new ExpenseShare(g.Key, Money.Sum(g.Select(e => e.Amount))))
                .OrderByDescending(s => s.Amount.Amount)]));
    }

    private static IEnumerable<Period> EachMonth(Period from, Period to)
    {
        for (var p = from; p <= to; p = p.AddMonths(1))
        {
            yield return p;
        }
    }
}
