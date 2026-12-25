using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>R-3: the won quotes the owner may still open a job from.</summary>
[AllowRoles(Role.Owner)]
public sealed record ListOpenableQuotesQuery : IQuery<Result<IReadOnlyList<OpenableQuote>>>;

public sealed class ListOpenableQuotesQueryHandler(IJobStore store) : IQueryHandler<ListOpenableQuotesQuery, Result<IReadOnlyList<OpenableQuote>>>
{
    public async ValueTask<Result<IReadOnlyList<OpenableQuote>>> Handle(ListOpenableQuotesQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<OpenableQuote>>.Ok(await store.OpenableQuotesAsync(cancellationToken).ConfigureAwait(false));
}
