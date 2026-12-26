using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>A customer link in force and the open quote it opens. The key is not stored, so it is not here either.</summary>
public sealed record UserApprovalLink(Guid LinkId, Guid QuoteId, string Number, string Title, string CustomerTitle, DateTimeOffset ExpiresAt);

/// <summary>
/// B-45: the links a user made and therefore knows. They work on when the user is closed, gets another
/// role or hands the quote over, because the customer holds the same link; the Owner decides which to end.
/// </summary>
[AllowRoles(Role.Owner)]
public sealed record ListUserApprovalLinksQuery(Guid UserId) : IQuery<Result<IReadOnlyList<UserApprovalLink>>>;

public sealed class ListUserApprovalLinksQueryHandler(IQuoteStore store, IQuoteUsers users, TimeProvider clock)
    : IQueryHandler<ListUserApprovalLinksQuery, Result<IReadOnlyList<UserApprovalLink>>>
{
    public async ValueTask<Result<IReadOnlyList<UserApprovalLink>>> Handle(ListUserApprovalLinksQuery query, CancellationToken cancellationToken)
    {
        // A closed user counts too: that is when the Owner needs this list.
        var names = await users.NamesAsync([query.UserId], cancellationToken).ConfigureAwait(false);
        return names.ContainsKey(query.UserId)
            ? Result<IReadOnlyList<UserApprovalLink>>.Ok(await store.ActiveLinksOfAsync(query.UserId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            : Result<IReadOnlyList<UserApprovalLink>>.Fail(QuoteAccess.NotFound);
    }
}
