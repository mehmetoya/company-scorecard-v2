using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Targets;

namespace Scorecard.Application.Targets;

/// <summary>
/// R-1, R-3: the whole fiscal year at once, amounts in fiscal order, blank = no target.
/// <paramref name="Version"/> is the one the client read, null when the year had no record (R-6).
/// </summary>
[AllowRoles(Role.Owner)]
public sealed record SaveTargetsCommand(int? Year, uint? Version, IReadOnlyList<string?>? Months, IReadOnlyList<string?>? Quarters) : ICommand<Result<TargetYearView>>;

public sealed class SaveTargetsCommandValidator : AbstractValidator<SaveTargetsCommand>
{
    public SaveTargetsCommandValidator()
    {
        RuleFor(c => c.Year).NotNull().WithMessage("Mali yıl seçin.").OverridePropertyName("year");
        RuleFor(c => c.Months).Must(m => m?.Count == TargetYear.MonthCount).WithMessage("On iki ay gönderilmeli.").OverridePropertyName("months");
        RuleFor(c => c.Quarters).Must(q => q?.Count == TargetYear.QuarterCount).WithMessage("Dört çeyrek gönderilmeli.").OverridePropertyName("quarters");
        RuleFor(c => c).Custom((command, context) =>
        {
            Check("months", command.Months, context);
            Check("quarters", command.Quarters, context);
        });
    }

    /// <summary>Every wrong amount on its own field (S-4): "months[1]", "quarters[0]".</summary>
    private static void Check(string name, IReadOnlyList<string?>? amounts, ValidationContext<SaveTargetsCommand> context)
    {
        for (var i = 0; i < (amounts?.Count ?? 0); i++)
        {
            if (TargetRules.Problem(amounts![i]) is { } problem)
            {
                context.AddFailure($"{name}[{i}]", problem);
            }
        }
    }
}

public sealed class SaveTargetsCommandHandler(ITargetStore store, ITargetUsers users, ITenantContext caller, ICurrentOrganization currentOrganization, TimeProvider clock)
    : ICommandHandler<SaveTargetsCommand, Result<TargetYearView>>
{
    public async ValueTask<Result<TargetYearView>> Handle(SaveTargetsCommand command, CancellationToken cancellationToken)
    {
        var organization = await currentOrganization.GetAsync(cancellationToken).ConfigureAwait(false);
        if (organization is null)
        {
            return Result<TargetYearView>.Fail(TargetRules.NoOrganization);
        }

        var fiscalYear = command.Year!.Value;
        var years = TargetRules.Selectable(TargetRules.CurrentYear(organization, clock), await store.YearsAsync(cancellationToken).ConfigureAwait(false));
        if (!years.Contains(fiscalYear))
        {
            return Result<TargetYearView>.Fail(TargetRules.UnknownYear);
        }

        var stored = await store.FindAsync(fiscalYear, cancellationToken).ConfigureAwait(false);
        if (stored?.Version != command.Version)
        {
            return Result<TargetYearView>.Fail(TargetRules.Changed);
        }

        var now = clock.GetUtcNow();
        var year = stored ?? new TargetYear(organization.TenantId, fiscalYear, organization.FiscalYearStartMonth, now);
        var changes = year.Set([.. command.Months!.Select(TargetRules.Amount)], [.. command.Quarters!.Select(TargetRules.Amount)], now);
        if (changes.Count == 0)
        {
            // R-4: nothing changed, so nothing is written, not even an empty year.
            return Result<TargetYearView>.Ok(await TargetRules.ViewAsync(year, stored is not null, years, store, users, cancellationToken).ConfigureAwait(false));
        }

        if (stored is null)
        {
            store.Add(year);
        }

        foreach (var change in changes)
        {
            store.Add(new EventLogEntry(Guid.CreateVersion7(now), year.TenantId, "Target", change.CellId, "target.changed", change.Before?.ToString(), change.After?.ToString(), caller.UserId, now));
        }

        return await store.SaveAsync(year, cancellationToken).ConfigureAwait(false)
            ? Result<TargetYearView>.Ok(await TargetRules.ViewAsync(year, true, years, store, users, cancellationToken).ConfigureAwait(false))
            : Result<TargetYearView>.Fail(TargetRules.Changed);
    }
}
