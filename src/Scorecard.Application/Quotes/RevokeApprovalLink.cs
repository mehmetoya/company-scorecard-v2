using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>Spec 0009, R-1: ends the active link, whatever the quote's state. Without one there is nothing to do.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record RevokeApprovalLinkCommand(Guid Id) : ICommand<Result<QuoteDetail>>;

public sealed class RevokeApprovalLinkCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<RevokeApprovalLinkCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(RevokeApprovalLinkCommand command, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        var quote = now is null ? null : await store.FindAsync(command.Id, QuoteAccess.VisibleTo(caller), cancellationToken).ConfigureAwait(false);
        if (quote is null)
        {
            return Result<QuoteDetail>.Fail(QuoteAccess.NotFound);
        }

        var entry = new EventLogEntry(Guid.CreateVersion7(now!.Instant), quote.TenantId, "Quote", quote.Id, "quote.link_revoked", null, null, caller.UserId, now.Instant);
        await store.RevokeLinkAsync(quote.Id, entry, cancellationToken).ConfigureAwait(false);
        return Result<QuoteDetail>.Ok(await QuoteAccess.DetailAsync(quote, store, users, now, cancellationToken).ConfigureAwait(false));
    }
}
