using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>R-3: the draft or the open revision goes to the customer (refused once its validity date has passed).</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record SendQuoteCommand(Guid Id, uint? Version) : ICommand<Result<QuoteDetail>>;

public sealed class SendQuoteCommandValidator : AbstractValidator<SendQuoteCommand>
{
    public SendQuoteCommandValidator() => QuoteAccess.Version(this, c => c.Version);
}

public sealed class SendQuoteCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<SendQuoteCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(SendQuoteCommand command, CancellationToken cancellationToken) =>
        await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (quote, now) => quote.Send(now.Instant, now.Today),
            "quote.sent",
            QuoteAccess.StatusAndRevision,
            cancellationToken).ConfigureAwait(false);
}
