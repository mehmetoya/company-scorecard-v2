using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

public sealed record JobSummary(int ActiveCount);

public sealed record JobList(JobSummary Summary, IReadOnlyList<JobListItem> Items);

/// <summary>S-1: every job of the organization; Sales and Finance read them all (R-8).</summary>
[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record ListJobsQuery(JobStatus? Status, string? Search) : IQuery<Result<JobList>>;

public sealed class ListJobsQueryValidator : AbstractValidator<ListJobsQuery>
{
    public ListJobsQueryValidator() => TypedText.OneLine(this, q => q.Search, "q", "Arama");
}

public sealed class ListJobsQueryHandler(IJobStore store) : IQueryHandler<ListJobsQuery, Result<JobList>>
{
    public async ValueTask<Result<JobList>> Handle(ListJobsQuery query, CancellationToken cancellationToken)
    {
        var items = await store.ListAsync(new JobFilter(query.Status, query.Search), cancellationToken).ConfigureAwait(false);
        var active = await store.ActiveCountAsync(cancellationToken).ConfigureAwait(false);
        return Result<JobList>.Ok(new JobList(new JobSummary(active), items));
    }
}
