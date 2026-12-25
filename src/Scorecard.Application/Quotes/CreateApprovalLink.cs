using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>The only answer that ever carries the key (spec 0009, R-1); the database holds its hash.</summary>
public sealed record CreatedApprovalLink(string Key, DateTimeOffset ExpiresAt, QuoteDetail Quote);

/// <summary>Spec 0009, R-1: a customer link for a sent, unexpired quote. It ends the previous link at once.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record CreateApprovalLinkCommand(Guid Id) : ICommand<Result<CreatedApprovalLink>>;

public sealed class CreateApprovalLinkCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<CreateApprovalLinkCommand, Result<CreatedApprovalLink>>
{
    public async ValueTask<Result<CreatedApprovalLink>> Handle(CreateApprovalLinkCommand command, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        var quote = now is null ? null : await store.FindAsync(command.Id, QuoteAccess.VisibleTo(caller), cancellationToken).ConfigureAwait(false);
        if (quote is null)
        {
            return Result<CreatedApprovalLink>.Fail(QuoteAccess.NotFound);
        }

        if (quote.CheckLinkable(now!.Today) is { } refused)
        {
            return Result<CreatedApprovalLink>.Fail(QuoteAccess.ToAppError(refused));
        }

        var key = QuoteLinkKey.Create();
        var link = new QuoteApprovalLink(Guid.CreateVersion7(now.Instant), quote.TenantId, quote.Id, key, caller.UserId, now.Instant);
        var until = link.ExpiresAt.ToString("O", CultureInfo.InvariantCulture);
        var entry = new EventLogEntry(Guid.CreateVersion7(now.Instant), quote.TenantId, "Quote", quote.Id, "quote.link_created", null, until, caller.UserId, now.Instant);
        return await store.ReplaceLinkAsync(link, entry, cancellationToken).ConfigureAwait(false)
            ? Result<CreatedApprovalLink>.Ok(new CreatedApprovalLink(key.Value, link.ExpiresAt, await QuoteAccess.DetailAsync(quote, store, users, now, cancellationToken).ConfigureAwait(false)))
            : Result<CreatedApprovalLink>.Fail(QuoteAccess.Changed);
    }
}
