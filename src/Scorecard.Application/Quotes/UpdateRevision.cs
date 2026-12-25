using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>R-3: the open (unsent) revision is edited until it is sent.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record UpdateRevisionCommand(Guid Id, uint? Version, string? Amount, DateOnly? ValidUntil, string? ScopeNote) : ICommand<Result<QuoteDetail>>;

public sealed class UpdateRevisionCommandValidator : AbstractValidator<UpdateRevisionCommand>
{
    public UpdateRevisionCommandValidator(ICurrentOrganization organization, TimeProvider clock)
    {
        QuoteAccess.Version(this, c => c.Version);
        QuoteAccess.RevisionTerms(this, c => c.Amount, c => c.ValidUntil, c => c.ScopeNote, organization, clock);
    }
}

public sealed class UpdateRevisionCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<UpdateRevisionCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(UpdateRevisionCommand command, CancellationToken cancellationToken)
    {
        var amount = new Money(QuoteAccess.ParseAmount(command.Amount)!.Value);
        return await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (quote, now) => quote.EditOpenRevision(amount, command.ValidUntil!.Value, command.ScopeNote, now.Instant, now.Today),
            null,
            _ => null,
            cancellationToken).ConfigureAwait(false);
    }
}
