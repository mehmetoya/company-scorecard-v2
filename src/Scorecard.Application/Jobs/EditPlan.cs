using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Jobs;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>One waiting line as the owner wants it; without an id it is a new line.</summary>
public sealed record PlanLineInput(Guid? Id, string? Period, string? Amount);

/// <summary>R-6: the complete list of waiting lines; a waiting line missing from it leaves the plan.</summary>
[AllowRoles(Role.Owner)]
public sealed record EditPlanCommand(Guid Id, uint? Version, IReadOnlyList<PlanLineInput>? Lines) : ICommand<Result<JobDetail>>;

public sealed class EditPlanCommandValidator : AbstractValidator<EditPlanCommand>
{
    public EditPlanCommandValidator()
    {
        JobAccess.Version(this, c => c.Version);
        RuleFor(c => c.Lines).Custom((lines, context) =>
        {
            if (lines is null || lines.Count > Job.MaxPlanLines)
            {
                context.AddFailure("lines", lines is null ? "Plan satırları eksik." : "Plan en çok 600 satır olabilir.");
                return;
            }

            for (var i = 0; i < lines.Count; i++)
            {
                if (!Period.TryParse(lines[i]?.Period, out _))
                {
                    context.AddFailure(Job.LineField(i, "period"), "Ay seçin.");
                }

                if (AmountInput.Check(lines[i]?.Amount) is { } message)
                {
                    context.AddFailure(Job.LineField(i, "amount"), message);
                }
            }
        });
    }
}

public sealed class EditPlanCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<EditPlanCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(EditPlanCommand command, CancellationToken cancellationToken)
    {
        var lines = command.Lines!.Select(l => new PlanLineEdit(
            l.Id,
            Period.TryParse(l.Period, out var period) ? period : throw new InvalidOperationException("Validated above."),
            new Money(AmountInput.Parse(l.Amount)!.Value))).ToList();
        return await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.EditPlan(lines, now.Instant),
            "job.plan_edited",
            JobAccess.WaitingLines,
            cancellationToken).ConfigureAwait(false);
    }
}
