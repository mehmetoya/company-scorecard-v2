using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>R-5: an open-ended job gets its last month; the waiting lines after it leave the plan.</summary>
[AllowRoles(Role.Owner)]
public sealed record EndJobCommand(Guid Id, uint? Version, string? LastMonth) : ICommand<Result<JobDetail>>;

public sealed class EndJobCommandValidator : AbstractValidator<EndJobCommand>
{
    public EndJobCommandValidator()
    {
        JobAccess.Version(this, c => c.Version);
        RuleFor(c => c.LastMonth).Must(m => Period.TryParse(m, out _)).WithMessage("Son ayı seçin.").OverridePropertyName("lastMonth");
    }
}

public sealed class EndJobCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<EndJobCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(EndJobCommand command, CancellationToken cancellationToken)
    {
        _ = Period.TryParse(command.LastMonth, out var lastMonth);
        return await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.End(lastMonth, now.Month, now.Instant),
            "job.ended",
            JobAccess.WaitingLines,
            cancellationToken).ConfigureAwait(false);
    }
}
