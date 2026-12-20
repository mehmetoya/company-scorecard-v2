using System.Globalization;
using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

/// <summary>R-3: after sending, a change opens the next revision; the earlier ones never change (BR-1).</summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record AddRevisionCommand(Guid Id, uint? Version, string? Amount, DateOnly? ValidUntil, string? ScopeNote) : ICommand<Result<QuoteDetail>>;

public sealed class AddRevisionCommandValidator : AbstractValidator<AddRevisionCommand>
{
    public AddRevisionCommandValidator(ICurrentOrganization organization, TimeProvider clock)
    {
        QuoteAccess.Version(this, c => c.Version);
        QuoteAccess.RevisionTerms(this, c => c.Amount, c => c.ValidUntil, c => c.ScopeNote, organization, clock);
    }
}

public sealed class AddRevisionCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<AddRevisionCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(AddRevisionCommand command, CancellationToken cancellationToken)
    {
        var amount = new Money(QuoteAccess.ParseAmount(command.Amount)!.Value);
        return await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (quote, now) => quote.AddRevision(amount, command.ValidUntil!.Value, command.ScopeNote, now.Instant, now.Today),
            "quote.revision_added",
            Describe,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>"Sent R0 450000.00" → "InRevision R1 420000.00".</summary>
    private static string Describe(Quote quote) =>
        string.Create(CultureInfo.InvariantCulture, $"{QuoteAccess.StatusAndRevision(quote)} {quote.Current.Amount}");
}
