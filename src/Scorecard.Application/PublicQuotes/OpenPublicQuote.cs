using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.PublicQuotes;

/// <summary>R-2: the customer opens the link. Every successful view is an event with the IP address (R-7).</summary>
[AllowAnonymousMessage]
public sealed record OpenPublicQuoteQuery(QuoteLinkKey? Key, string IpAddress) : IQuery<Result<PublicQuoteView>>;

public sealed class OpenPublicQuoteQueryHandler(IPublicQuoteStore store, IPublicQuoteLimits limits, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<OpenPublicQuoteQuery, Result<PublicQuoteView>>
{
    public async ValueTask<Result<PublicQuoteView>> Handle(OpenPublicQuoteQuery query, CancellationToken cancellationToken)
    {
        var link = query.Key is null ? null : await store.FindLinkAsync(query.Key, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return Result<PublicQuoteView>.Fail(PublicQuoteView.LinkInvalid);
        }

        if (limits.TakeRequest(link.Id) is { } wait)
        {
            return Result<PublicQuoteView>.Fail(PublicQuoteView.LimitReached(wait));
        }

        var owner = await organization.GetAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("A link belongs to an organization.");
        var now = OrganizationNow.Of(clock, owner.TimeZone);
        var quote = await store.QuoteAsync(link.QuoteId, cancellationToken).ConfigureAwait(false);
        var approval = await store.ApprovalAsync(link.QuoteId, cancellationToken).ConfigureAwait(false);
        var seen = string.Create(CultureInfo.InvariantCulture, $"{quote.Status} R{quote.LastSent?.Number}");
        store.Add(new EventLogEntry(Guid.CreateVersion7(now.Instant), quote.TenantId, "Quote", quote.Id, "quote.viewed", null, seen, EventLogEntry.PublicActor, now.Instant, query.IpAddress));
        if (!await store.SaveAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("A view changes nothing that could have changed.");
        }

        return Result<PublicQuoteView>.Ok(PublicQuoteView.Of(owner.Name, quote, link, approval, now.Today));
    }
}
