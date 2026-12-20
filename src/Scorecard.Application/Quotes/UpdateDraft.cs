using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>R-3: a draft's R0 is edited in place; no new version, no event (nothing reached the customer).</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record UpdateDraftCommand(Guid Id, uint? Version, Guid? CustomerId, string? Title, string? Amount, DateOnly? ValidUntil, string? ScopeNote) : ICommand<Result<QuoteDetail>>;

public sealed class UpdateDraftCommandValidator : AbstractValidator<UpdateDraftCommand>
{
    public UpdateDraftCommandValidator(ICurrentOrganization organization, TimeProvider clock)
    {
        QuoteAccess.Version(this, c => c.Version);
        RuleFor(c => c.CustomerId).Must(id => id is not null && id != Guid.Empty).WithMessage("Müşteri seçin.").OverridePropertyName("customerId");
        QuoteAccess.Title(this, c => c.Title);
        QuoteAccess.RevisionTerms(this, c => c.Amount, c => c.ValidUntil, c => c.ScopeNote, organization, clock);
    }
}

public sealed class UpdateDraftCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<UpdateDraftCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(UpdateDraftCommand command, CancellationToken cancellationToken)
    {
        var customerId = command.CustomerId!.Value;
        var customerFound = await store.CustomerTitleAsync(customerId, cancellationToken).ConfigureAwait(false) is not null;
        var amount = new Money(QuoteAccess.ParseAmount(command.Amount)!.Value);
        return await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (quote, now) => customerFound
                ? quote.EditDraft(customerId, command.Title!, amount, command.ValidUntil!.Value, command.ScopeNote, now.Instant, now.Today)
                : new DomainError("customer_not_found", "Müşteri bulunamadı.", "customerId"),
            null,
            _ => null,
            cancellationToken).ConfigureAwait(false);
    }
}
