using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>
/// Spec 0006 R-7: four views that share no line. The first three hold the waiting lines of active jobs,
/// by month; the last one everything collected, a cancelled job's money included (plan 0006, R-3/R-4).
/// </summary>
public enum CollectionView
{
    Overdue = 1,
    ThisMonth = 2,
    Upcoming = 3,
    Collected = 4,
}

/// <summary>A revenue line with its job; <see cref="JobVersion"/> is what a change of it sends back.</summary>
public sealed record CollectionItem(
    Guid JobId, string JobNumber, string JobTitle, string CustomerTitle, uint JobVersion, Guid LineId, string Period, Money Amount,
    RevenueLineStatus Status, int DaysOverdue, DateOnly? CollectedOn, string? CollectedByName, string? Note, bool IsRemainder);

/// <summary>The lines of one view and their total.</summary>
public sealed record CollectionList(DateOnly Today, CollectionView View, Money Total, int Count, IReadOnlyList<CollectionItem> Items);

[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record ListCollectionsQuery(CollectionView View) : IQuery<Result<CollectionList>>;

public sealed class ListCollectionsQueryValidator : AbstractValidator<ListCollectionsQuery>
{
    public ListCollectionsQueryValidator() => RuleFor(q => q.View).IsInEnum();
}

public sealed class ListCollectionsQueryHandler(IJobStore store, IOpenEndedPlans plans, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<ListCollectionsQuery, Result<CollectionList>>
{
    public async ValueTask<Result<CollectionList>> Handle(ListCollectionsQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        if (now is null)
        {
            return Result<CollectionList>.Fail(JobAccess.NotFound);
        }

        await plans.ExtendAsync(now.Month, now.Instant, cancellationToken).ConfigureAwait(false);
        var items = await store.CollectionsAsync(query.View, now.Today, cancellationToken).ConfigureAwait(false);
        return Result<CollectionList>.Ok(new CollectionList(now.Today, query.View, Money.Sum(items.Select(i => i.Amount)), items.Count, items));
    }
}
