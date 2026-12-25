using System.Globalization;
using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

public enum QuoteOutcome
{
    Won = 1,
    Lost = 2,
    Abandoned = 3,
}

/// <summary>
/// R-4: won or lost only once sent; abandoned from any open state; lost needs a reason (BR-3).
/// Closing is final (BR-2). Winning opens the quote's job in the same save (BR-4, spec 0005 R-2),
/// with the chosen plan or, without one, the whole amount in the current month.
/// </summary>
[AllowRoles(Role.Owner, Role.Sales)]
public sealed record CloseQuoteCommand(Guid Id, uint? Version, QuoteOutcome? Outcome, LossReason? LossReason, RevenuePlanInput? Plan = null) : ICommand<Result<QuoteDetail>>;

public sealed class CloseQuoteCommandValidator : AbstractValidator<CloseQuoteCommand>
{
    public CloseQuoteCommandValidator()
    {
        QuoteAccess.Version(this, c => c.Version);
        RuleFor(c => c.Outcome).NotNull().WithMessage("Sonuç seçin.").IsInEnum().OverridePropertyName("outcome");
        RuleFor(c => c.LossReason).NotNull().When(c => c.Outcome == QuoteOutcome.Lost).WithMessage("Kayıp nedeni seçin.").OverridePropertyName("lossReason");
        RuleFor(c => c.LossReason).IsInEnum().OverridePropertyName("lossReason");
        RevenuePlanInput.Rules(this, c => c.Outcome == QuoteOutcome.Won ? c.Plan : null);
    }
}

public sealed class CloseQuoteCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, IWonQuoteJobs jobs, TimeProvider clock)
    : ICommandHandler<CloseQuoteCommand, Result<QuoteDetail>>
{
    public async ValueTask<Result<QuoteDetail>> Handle(CloseQuoteCommand command, CancellationToken cancellationToken) =>
        await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock)
            {
                BeforeSave = async (quote, now, ct) => quote.Status == QuoteStatus.Won
                    ? await jobs.AddAsync(quote, command.Plan, caller.UserId, now, ct).ConfigureAwait(false)
                    : null,
            },
            command.Id,
            command.Version!.Value,
            (quote, now) => command.Outcome switch
            {
                QuoteOutcome.Won => quote.Win(now.Instant),
                QuoteOutcome.Lost => quote.Lose(command.LossReason, now.Instant),
                _ => quote.Abandon(now.Instant),
            },
            "quote.closed",
            Describe,
            cancellationToken).ConfigureAwait(false);

    /// <summary>"Sent R1" → "Won R1 395000.00" or "Lost R1 Price".</summary>
    private static string Describe(Quote quote) => quote.Status switch
    {
        QuoteStatus.Won => string.Create(CultureInfo.InvariantCulture, $"{QuoteAccess.StatusAndRevision(quote)} {quote.WonAmount}"),
        QuoteStatus.Lost => $"{QuoteAccess.StatusAndRevision(quote)} {quote.LossReason}",
        _ => QuoteAccess.StatusAndRevision(quote),
    };
}
