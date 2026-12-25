using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>S-1: the selected job and its plan; another organization's job is "not found" (R-8).</summary>
[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record GetJobQuery(Guid Id) : IQuery<Result<JobDetail>>;

public sealed class GetJobQueryHandler(IJobStore store, IOpenEndedPlans plans, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<GetJobQuery, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(GetJobQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        return now is null
            ? Result<JobDetail>.Fail(JobAccess.NotFound)
            : await JobAccess.ReadAsync(store, plans, query.Id, now, cancellationToken).ConfigureAwait(false);
    }
}
