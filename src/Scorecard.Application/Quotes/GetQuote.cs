using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>R-5: the selected quote and its revision chain; a quote the caller may not see is "not found" (R-7).</summary>
[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record GetQuoteQuery(Guid Id) : IQuery<Result<QuoteDetail>>;

public sealed class GetQuoteQueryHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<GetQuoteQuery, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(GetQuoteQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        var quote = now is null ? null : await store.FindAsync(query.Id, QuoteAccess.VisibleTo(caller), cancellationToken).ConfigureAwait(false);
        return quote is null
            ? Result<QuoteDetail>.Fail(QuoteAccess.NotFound)
            : Result<QuoteDetail>.Ok(await QuoteAccess.DetailAsync(quote, store, users, now!, cancellationToken).ConfigureAwait(false));
    }
}
