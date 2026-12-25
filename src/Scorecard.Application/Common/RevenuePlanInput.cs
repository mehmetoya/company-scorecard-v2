using FluentValidation;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;

namespace Scorecard.Application.Common;

/// <summary>
/// The allocation a user chooses when a job is opened (spec 0005, R-4). It lives here because both
/// the quote feature (closing as won) and the job feature take it (docs/architecture.md, rule 5).
/// </summary>
public sealed record RevenuePlanInput(AllocationKind? Kind, string? FirstMonth, int? Installments, string? LastMonth)
{
    /// <summary>The chosen allocation; without one, the whole amount in the current month (R-2).</summary>
    public static (RevenueAllocation? Allocation, DomainError? Error) Resolve(RevenuePlanInput? plan, Period currentMonth)
    {
        if (plan is null)
        {
            return (RevenueAllocation.InOneMonth(currentMonth), null);
        }

        if (!Period.TryParse(plan.FirstMonth, out var first))
        {
            return (null, new DomainError("first_month_required", "İlk ayı seçin.", "firstMonth"));
        }

        Period? last = Period.TryParse(plan.LastMonth, out var parsed) ? parsed : null;
        return RevenueAllocation.Create(plan.Kind ?? 0, first, plan.Installments, last);
    }

    /// <summary>The plan's own rules beside the other fields' ones, so a form shows every error at once (S-3).</summary>
    public static void Rules<T>(AbstractValidator<T> validator, Func<T, RevenuePlanInput?> plan)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => c).Custom((command, context) =>
        {
            if (plan(command) is { } chosen && Resolve(chosen, default).Error is { } error)
            {
                context.AddFailure(error.Field ?? "kind", error.Message);
            }
        });
    }
}
