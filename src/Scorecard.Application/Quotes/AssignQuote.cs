using System.Globalization;
using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>R-7: only the Owner hands a quote over, and only to an Owner or Sales user of the same organization.</summary>
[AllowRoles(Role.Owner)]
public sealed record AssignQuoteCommand(Guid Id, uint? Version, Guid? UserId) : ICommand<Result<QuoteDetail>>;

public sealed class AssignQuoteCommandValidator : AbstractValidator<AssignQuoteCommand>
{
    public AssignQuoteCommandValidator()
    {
        QuoteAccess.Version(this, c => c.Version);
        RuleFor(c => c.UserId).Must(id => id is not null && id != Guid.Empty).WithMessage("Yeni sorumluyu seçin.").OverridePropertyName("userId");
    }
}

public sealed class AssignQuoteCommandHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<AssignQuoteCommand, Result<QuoteDetail>>
{
    public static readonly DomainError NotAssignable = new("responsible_not_allowed", "Teklif yalnız kurumunuzdaki bir Sahip ya da Satış kullanıcısına devredilebilir.", "userId");

    public async ValueTask<Result<QuoteDetail>> Handle(AssignQuoteCommand command, CancellationToken cancellationToken)
    {
        var target = command.UserId!.Value;

        // A user of another organization has no role here: refused like a finance or viewer user.
        var role = await users.RoleOfAsync(target, cancellationToken).ConfigureAwait(false);
        var allowed = role is Role.Owner or Role.Sales;
        return await QuoteAccess.ChangeAsync(
            new QuoteCommandContext(store, users, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (quote, now) => allowed ? quote.Assign(target, now.Instant) : NotAssignable,
            "quote.assigned",
            quote => quote.ResponsibleUserId.ToString("D", CultureInfo.InvariantCulture),
            cancellationToken).ConfigureAwait(false);
    }
}
