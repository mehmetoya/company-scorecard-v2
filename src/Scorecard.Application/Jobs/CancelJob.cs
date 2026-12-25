using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Jobs;

/// <summary>R-7: final; the waiting lines stay visible but count in no total.</summary>
[AllowRoles(Role.Owner)]
public sealed record CancelJobCommand(Guid Id, uint? Version) : ICommand<Result<JobDetail>>;

public sealed class CancelJobCommandValidator : AbstractValidator<CancelJobCommand>
{
    public CancelJobCommandValidator() => JobAccess.Version(this, c => c.Version);
}

public sealed class CancelJobCommandHandler(IJobStore store, IOpenEndedPlans plans, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : ICommandHandler<CancelJobCommand, Result<JobDetail>>
{
    public async ValueTask<Result<JobDetail>> Handle(CancelJobCommand command, CancellationToken cancellationToken) =>
        await JobAccess.ChangeAsync(
            new JobCommandContext(store, plans, caller, organization, clock),
            command.Id,
            command.Version!.Value,
            (job, now) => job.Cancel(now.Instant),
            "job.cancelled",
            job => job.Status.ToString(),
            cancellationToken).ConfigureAwait(false);
}
