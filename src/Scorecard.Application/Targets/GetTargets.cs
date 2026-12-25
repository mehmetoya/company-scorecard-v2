using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Targets;

namespace Scorecard.Application.Targets;

/// <summary>One fiscal year's targets with their history; the current fiscal year when none is asked for (R-5: Owner only).</summary>
[AllowRoles(Role.Owner)]
public sealed record GetTargetsQuery(int? Year) : IQuery<Result<TargetYearView>>;

public sealed class GetTargetsQueryHandler(ITargetStore store, ITargetUsers users, ICurrentOrganization currentOrganization, TimeProvider clock)
    : IQueryHandler<GetTargetsQuery, Result<TargetYearView>>
{
    public async ValueTask<Result<TargetYearView>> Handle(GetTargetsQuery query, CancellationToken cancellationToken)
    {
        var organization = await currentOrganization.GetAsync(cancellationToken).ConfigureAwait(false);
        if (organization is null)
        {
            return Result<TargetYearView>.Fail(TargetRules.NoOrganization);
        }

        var current = TargetRules.CurrentYear(organization, clock);
        var years = TargetRules.Selectable(current, await store.YearsAsync(cancellationToken).ConfigureAwait(false));
        var fiscalYear = query.Year ?? current;
        if (!years.Contains(fiscalYear))
        {
            return Result<TargetYearView>.Fail(TargetRules.UnknownYear);
        }

        var stored = await store.FindAsync(fiscalYear, cancellationToken).ConfigureAwait(false);
        var year = stored ?? new TargetYear(organization.TenantId, fiscalYear, organization.FiscalYearStartMonth, clock.GetUtcNow());
        return Result<TargetYearView>.Ok(await TargetRules.ViewAsync(year, stored is not null, years, store, users, cancellationToken).ConfigureAwait(false));
    }
}
