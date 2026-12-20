using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>R-1/R-2: Owner and Sales open a draft; it is numbered at once and its opener is responsible for it.</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record CreateQuoteCommand(Guid? CustomerId, string? Title, string? Amount, DateOnly? ValidUntil, string? ScopeNote) : ICommand<Result<QuoteDetail>>;

public sealed class CreateQuoteCommandValidator : AbstractValidator<CreateQuoteCommand>
{
    public CreateQuoteCommandValidator(ICurrentOrganization organization, TimeProvider clock)
    {
        RuleFor(c => c.CustomerId).Must(id => id is not null && id != Guid.Empty).WithMessage("Müşteri seçin.").OverridePropertyName("customerId");
        QuoteAccess.Title(this, c => c.Title);
        QuoteAccess.RevisionTerms(this, c => c.Amount, c => c.ValidUntil, c => c.ScopeNote, organization, clock);
    }
}

public sealed class CreateQuoteCommandHandler(IQuoteStore store, IQuoteUsers users, IQuoteNumbers numbers, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<CreateQuoteCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(CreateQuoteCommand command, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        if (now is null)
        {
            return Result<QuoteDetail>.Fail(QuoteAccess.NoOrganization);
        }

        // Another organization's customer is as unknown as a missing one (R-8).
        var customerId = command.CustomerId!.Value;
        if (await store.CustomerTitleAsync(customerId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<QuoteDetail>.Fail(QuoteAccess.NotFound);
        }

        var amount = new Money(QuoteAccess.ParseAmount(command.Amount)!.Value);
        var terms = Quote.CheckTerms(command.Title!, amount, command.ValidUntil!.Value, command.ScopeNote, now.Today);
        if (terms is not null)
        {
            return Result<QuoteDetail>.Fail(QuoteAccess.ToAppError(terms));
        }

        var year = QuoteNumber.YearOf(now.Instant, now.TimeZone);
        var sequence = await numbers.NextAsync(year, cancellationToken).ConfigureAwait(false);
        var id = Guid.CreateVersion7(now.Instant);
        var (quote, error) = Quote.Open(id, caller.TenantId, new QuoteNumber(year, sequence), customerId, command.Title!, amount, command.ValidUntil.Value, command.ScopeNote, caller.UserId, now.Instant, now.Today);
        if (error is not null)
        {
            return Result<QuoteDetail>.Fail(QuoteAccess.ToAppError(error));
        }

        store.Add(quote!);
        store.Add(new EventLogEntry(Guid.CreateVersion7(now.Instant), caller.TenantId, "Quote", id, "quote.opened", null, QuoteAccess.StatusAndRevision(quote!), caller.UserId, now.Instant));
        await store.SaveAsync(quote!, null, cancellationToken).ConfigureAwait(false);
        return Result<QuoteDetail>.Ok(await QuoteAccess.DetailAsync(quote!, store, users, now, cancellationToken).ConfigureAwait(false));
    }
}
