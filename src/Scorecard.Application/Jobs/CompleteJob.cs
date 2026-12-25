using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>R-7: only once no line is waiting (an open-ended job is ended first).</summary>
[AllowRoles(Role.Owner)]
public sealed record CompleteJobCommand(Guid Id, uint? Version) : ICommand<Result<JobDetail>>;

public sealed class CompleteJobCommandValidator : AbstractValidator<CompleteJobCommand>
{
    public CompleteJobCommandValidator() => JobAccess.Version(this, c => c.Version);
}

public sealed class CompleteJobCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<CompleteJobCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(CompleteJobCommand command, CancellationToken cancellationToken) =>
        await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.Complete(now.Instant),
            "job.completed",
            job => job.Status.ToString(),
            cancellationToken).ConfigureAwait(false);
}
